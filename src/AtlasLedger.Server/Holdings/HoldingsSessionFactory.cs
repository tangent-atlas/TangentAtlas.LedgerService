// <copyright file="HoldingsSessionFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using Bellerophon.Rules;
    using Bellerophon.Rules.NRules;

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
