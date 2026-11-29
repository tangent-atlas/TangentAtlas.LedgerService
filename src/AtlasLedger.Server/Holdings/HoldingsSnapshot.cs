// <copyright file="HoldingsSnapshot.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using Bellerophon.Rules;
    using Bellerophon.Rules.NRules;

    /// <summary>
    /// What a tenant's events added up to at the end of a rules cycle: immutable, so readers never wait on the rules or the
    /// ledger's lock (architecture §8.3: derived values come from the engine's published snapshot).
    /// </summary>
    /// <param name="TenantId">The tenant.</param>
    /// <param name="AsOf">When the cycle ran.</param>
    /// <param name="Positions">Every holding, by account and asset: cash, stocks, funds and the rest alike.</param>
    /// <param name="Prices">Every priced asset's effective price, in its quote currency.</param>
    /// <param name="Rates">Every published rate between currencies.</param>
    /// <param name="Orders">Every order's state.</param>
    /// <param name="Flows">Every account's net contributions.</param>
    /// <param name="Accounts">Every account.</param>
    /// <param name="Governances">Every account's governance: the model that governs it, and its book.</param>
    /// <param name="Models">Every model.</param>
    /// <param name="Weights">Every model's weights.</param>
    /// <param name="Proposals">Every account's proposed allocations.</param>
    /// <param name="Problems">Every event the log holds that is left out of what is derived, and why.</param>
    public sealed record HoldingsSnapshot(
        Guid TenantId,
        DateTimeOffset AsOf,
        IReadOnlyList<PositionState> Positions,
        IReadOnlyList<EffectivePrice> Prices,
        IReadOnlyList<CurrencyRate> Rates,
        IReadOnlyList<Orders.OrderState> Orders,
        IReadOnlyList<AccountFlow> Flows,
        IReadOnlyList<AccountFact> Accounts,
        IReadOnlyList<Portfolios.Governance> Governances,
        IReadOnlyList<ModelFact> Models,
        IReadOnlyList<WeightFact> Weights,
        IReadOnlyList<Orders.ProposedAllocations> Proposals,
        IReadOnlyList<EventProblem> Problems,
        IReadOnlyList<AccountHistory> Histories);

    /// <summary>
    /// The latest snapshot of each tenant.  In memory only: derived state is never persisted, and it is rebuilt from the
    /// events when the rules start again.
    /// </summary>
    public sealed class HoldingsStore
    {
        private readonly ConcurrentDictionary<Guid, HoldingsSnapshot> snapshots = new ConcurrentDictionary<Guid, HoldingsSnapshot>();

        /// <summary>
        /// Replaces a tenant's snapshot.
        /// </summary>
        /// <param name="snapshot">The new snapshot.</param>
        public void Publish(HoldingsSnapshot snapshot)
        {
            ArgumentNullException.ThrowIfNull(snapshot);
            this.snapshots[snapshot.TenantId] = snapshot;
        }

        /// <summary>
        /// Finds a tenant's latest snapshot.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <returns>The snapshot, or null if the rules haven't run for the tenant since the server started.</returns>
        public HoldingsSnapshot? Find(Guid tenantId) => this.snapshots.TryGetValue(tenantId, out var snapshot) ? snapshot : null;

        /// <summary>
        /// Forgets every snapshot, when the rules engine stops: no engine, no holdings, rather than holdings that have
        /// stopped moving.
        /// </summary>
        public void Clear() => this.snapshots.Clear();
    }

    /// <summary>
    /// Makes each tenant's NRules session, and after every cycle publishes what the holdings rules derived.  It also keeps
    /// the session's clock fact, moved on once a minute, so overrides expire.
    /// </summary>
    public sealed class HoldingsSessionFactory : IRulesSessionFactory
    {
        private readonly NRulesSessionFactory inner;

        private readonly HoldingsStore store;

        private readonly TimeProvider timeProvider;

        /// <summary>
        /// Initializes a new instance of the <see cref="HoldingsSessionFactory"/> class.
        /// </summary>
        /// <param name="inner">The factory of the NRules sessions, holding every rule (compliance and holdings).</param>
        /// <param name="store">Where snapshots are published.</param>
        /// <param name="timeProvider">The clock.</param>
        public HoldingsSessionFactory(NRulesSessionFactory inner, HoldingsStore store, TimeProvider timeProvider)
        {
            this.inner = inner;
            this.store = store;
            this.timeProvider = timeProvider;
        }

        /// <inheritdoc/>
        public IRulesSession CreateSession(IRulesTenant tenant)
        {
            ArgumentNullException.ThrowIfNull(tenant);
            var actions = (LedgerRuleActions?)tenant.GetService(typeof(LedgerRuleActions)) ?? throw new InvalidOperationException("The rules tenant serves no rule actions.");
            return new HoldingsSession((NRulesSession)this.inner.CreateSession(tenant), tenant.TenantId, this.store, actions, this.timeProvider);
        }

        private sealed class HoldingsSession : IRulesSession
        {
            private readonly NRulesSession inner;

            private readonly Guid tenantId;

            private readonly HoldingsStore store;

            private readonly LedgerRuleActions actions;

            private readonly TimeProvider timeProvider;

            private ClockFact? clock;

            public HoldingsSession(NRulesSession inner, Guid tenantId, HoldingsStore store, LedgerRuleActions actions, TimeProvider timeProvider)
            {
                this.inner = inner;
                this.tenantId = tenantId;
                this.store = store;
                this.actions = actions;
                this.timeProvider = timeProvider;
            }

            public void Apply(IReadOnlyList<FactChange> changes) => this.inner.Apply(changes);

            public int Fire()
            {
                var now = this.timeProvider.GetUtcNow();
                var minute = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMinute), TimeSpan.Zero);
                if (this.clock is null)
                {
                    this.clock = new ClockFact(minute);
                    this.inner.Session.Insert(this.clock);
                }
                else if (this.clock.Now != minute)
                {
                    this.clock = new ClockFact(minute);
                    this.inner.Session.Update(this.clock);
                }

                var fired = this.inner.Fire();
                var session = this.inner.Session;
                this.store.Publish(new HoldingsSnapshot(
                    this.tenantId,
                    now,
                    session.Query<PositionState>().ToArray(),
                    session.Query<EffectivePrice>().ToArray(),
                    session.Query<CurrencyRate>().ToArray(),
                    session.Query<Orders.OrderState>().ToArray(),
                    session.Query<AccountFlowSet>().SelectMany(set => set.Flows).ToArray(),
                    session.Query<AccountFact>().ToArray(),
                    session.Query<Portfolios.Governance>().ToArray(),
                    session.Query<ModelFact>().ToArray(),
                    session.Query<WeightFact>().ToArray(),
                    session.Query<Orders.ProposedAllocations>().ToArray(),
                    session.Query<EventProblem>().ToArray(),
                    session.Query<AccountHistorySet>().SelectMany(set => set.Histories).ToArray()));
                this.actions.Add(DerivedTables.Materialize(
                    session.Query<PositionState>().ToArray(),
                    session.Query<EffectivePrice>().ToArray(),
                    session.Query<CurrencyRate>().ToArray(),
                    session.Query<AccountFlowSet>().SelectMany(set => set.Flows).ToArray(),
                    session.Query<AccountHistorySet>().SelectMany(set => set.Histories).ToArray(),
                    session.Query<Accounting.PortfolioBooksSet>().ToArray(),
                    session.Query<Orders.CashShareSet>().ToArray()));
                return fired;
            }
        }
    }
}
