// <copyright file="HoldingsSessionFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Bellerophon.Rules;
    using Bellerophon.Rules.NRules;

    /// <summary>
    /// Makes each tenant's NRules session and runs its cycle: it keeps the session's facts from outside the ledger (the clock,
    /// moved on once a minute so overrides expire; the trading window; the rankings in force),
    /// fires the rules, publishes what they derived, and records the cycle's decisions: the derived tables, and the alerts
    /// brought in line with the breaches.
    /// </summary>
    public sealed class HoldingsSessionFactory : IRulesSessionFactory
    {
        private readonly NRulesSessionFactory inner;

        private readonly HoldingsStore store;

        private readonly Trading.RankingBook rankings;

        private readonly Switches.ServiceSwitch trading;

        private readonly TimeProvider timeProvider;

        private readonly Trading.TradingSchedule schedule;
        private readonly Brokers.BrokerDifferences differences;

        /// <summary>
        /// Initializes a new instance of the <see cref="HoldingsSessionFactory"/> class.
        /// </summary>
        /// <param name="inner">The factory of the NRules sessions, holding every rule.</param>
        /// <param name="store">Where snapshots are published.</param>
        /// <param name="rankings">The rankings in force.</param>
        /// <param name="switchboard">The services' switches: the trading switch opens the trading window.</param>
        /// <param name="schedule">Each broker's run and cutoff.</param>
        /// <param name="differences">What the brokers say that the log doesn't, shown as alerts.</param>
        /// <param name="timeProvider">The clock.</param>
        public HoldingsSessionFactory(NRulesSessionFactory inner, HoldingsStore store, Trading.RankingBook rankings, Switches.ServiceSwitchboard switchboard, Trading.TradingSchedule schedule, Brokers.BrokerDifferences differences, TimeProvider timeProvider)
        {
            ArgumentNullException.ThrowIfNull(switchboard);
            this.schedule = schedule;
            this.differences = differences;
            this.inner = inner;
            this.store = store;
            this.rankings = rankings;
            this.trading = switchboard[Switches.ServiceSwitchboard.Trading];
            this.timeProvider = timeProvider;
        }

        /// <inheritdoc/>
        public IRulesSession CreateSession(IRulesTenant tenant)
        {
            ArgumentNullException.ThrowIfNull(tenant);
            var actions = (LedgerRuleActions?)tenant.GetService(typeof(LedgerRuleActions)) ?? throw new InvalidOperationException("The rules tenant serves no rule actions.");
            return new HoldingsSession((NRulesSession)this.inner.CreateSession(tenant), tenant.TenantId, actions, this);
        }

        private sealed class HoldingsSession : IRulesSession
        {
            private readonly NRulesSession inner;

            private readonly Guid tenantId;

            private readonly HoldingsSessionFactory factory;

            private readonly LedgerRuleActions actions;

            private readonly Trading.RunMoves moves = new Trading.RunMoves();

            private ClockFact? clock;

            private Trading.TradingWindowFact? window;

            private Trading.PriceClockFact? priceClock;

            private IReadOnlyList<Trading.RankedCompanyFact> ranked = [];

            public HoldingsSession(NRulesSession inner, Guid tenantId, LedgerRuleActions actions, HoldingsSessionFactory factory)
            {
                this.inner = inner;
                this.tenantId = tenantId;
                this.actions = actions;
                this.factory = factory;
            }

            public void Apply(IReadOnlyList<FactChange> changes) => this.inner.Apply(changes);

            public int Fire()
            {
                var now = this.factory.timeProvider.GetUtcNow();
                this.KeepTime(now);
                this.KeepRankings();
                var fired = this.inner.Fire();
                var session = this.inner.Session;

                // The rules' breaches, and what the brokers say that the log doesn't (their records, compared each day).
                // A broker that isn't answering already says that prices aren't updating: one cause, one alert.
                var differences = this.factory.differences.For(this.tenantId);
                var isUnreachable = differences.Any(breach => breach.Rule == Trading.BreachRules.Named(Trading.BreachRules.BrokerUnreachable, breach.NodeId));
                var breaches = session.Query<Trading.Breach>().AsEnumerable().Where(breach => !isUnreachable || breach.Rule != Trading.BreachRules.StalePrices).Concat(differences).ToArray();
                this.factory.store.Publish(new HoldingsSnapshot(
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
                    session.Query<Trading.TargetSet>().AsEnumerable().SelectMany(set => set.Targets).ToArray(),
                    session.Query<Trading.Allocation>().ToArray(),
                    breaches,
                    session.Query<EventProblem>().ToArray(),
                    session.Query<AccountHistorySet>().SelectMany(set => set.Histories).ToArray(),
                    session.Query<Accounting.PortfolioBooksSet>().ToArray()));
                this.actions.Add(DerivedTables.Materialize(
                    session.Query<PositionState>().ToArray(),
                    session.Query<EffectivePrice>().ToArray(),
                    session.Query<CurrencyRate>().ToArray(),
                    session.Query<AccountFlowSet>().SelectMany(set => set.Flows).ToArray(),
                    session.Query<AccountHistorySet>().SelectMany(set => set.Histories).ToArray(),
                    session.Query<Accounting.PortfolioBooksSet>().ToArray(),
                    session.Query<Trading.InvestedShare>().ToArray(),
                    session.Query<Trading.Allocation>().ToArray()));

                // Rules decide, the cycle writes (architecture, December 11, 2026): every change the rules call for is read here,
                // from the facts they settled on, and written in the cycle's transaction; no rule writes from its own action,
                // which can fire on a state the cycle only passes through.  First the index companies the household has no
                // asset for yet.
                var companies = session.Query<Trading.CompanyAssetsDecision>().AsEnumerable().SelectMany(decision => decision.Missing).DistinctBy(member => member.AssetId).OrderBy(member => member.AssetId).ToArray();
                if (companies.Length > 0)
                {
                    this.actions.Add(transaction =>
                    {
                        foreach (var member in companies)
                        {
                            Trading.CompanyAssetsRule.Create(transaction, member);
                        }
                    });
                }

                // A personal index's weights, as the rules settled on them, written into its model.  A portfolio whose model
                // changes in this cycle doesn't run on the rows it replaces: it runs in the next cycle, on the new ones.
                var rewritten = this.moves.Take(session.Query<Trading.IndexModelWeightsDecision>());
                if (rewritten.Count > 0)
                {
                    this.actions.Add(transaction =>
                    {
                        foreach (var decision in rewritten)
                        {
                            Trading.IndexModelWeights.Write(transaction, decision.Model, decision.Wanted, decision.Stored, decision.RebalanceDay ?? MarketCalendar.NextCloseDay(now));
                        }
                    });
                }

                // The run (state-machine design §15), on the facts the rules settled on: never from a rule's action, which can
                // fire on a state the cycle only passes through.
                var run = Trading.PortfolioRuns.Of(now, this.factory.trading.IsOn, this.factory.schedule, new Trading.RunFacts(
                    [.. session.Query<Trading.TargetSet>().AsEnumerable().Where(set => rewritten.All(decision => decision.PortfolioId != set.PortfolioId))],
                    [.. session.Query<Trading.Balance>()],
                    [.. session.Query<Trading.Allocation>()],
                    [.. session.Query<Orders.OrderState>()],
                    [.. session.Query<TradeAllocationFact>()],
                    [.. session.Query<AtlasLedger.Model.AllocationClearedEvent>()],
                    [.. session.Query<PortfolioRunFact>()],
                    [.. session.Query<Trading.TradingAccount>()],
                    [.. session.Query<AccountFact>()],
                    [.. session.Query<InstitutionFact>()]));
                if (!run.IsEmpty)
                {
                    this.actions.Add(transaction => Trading.PortfolioRuns.Write(transaction, run, now));
                }

                if (Trading.BreachReconciler.Reconcile(breaches, session.Query<AlertFact>()) is { } reconcile)
                {
                    this.actions.Add(reconcile);
                }

                return fired;
            }

            private void KeepTime(DateTimeOffset now)
            {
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

                // How old a price may be moves on every five minutes while the market is open, and only the stale prices alert reads it.
                var priceClock = new Trading.PriceClockFact(Trading.TradingWindow.PricesSince(now));
                if (this.priceClock != priceClock)
                {
                    if (this.priceClock is not null)
                    {
                        this.inner.Session.Retract(this.priceClock);
                    }

                    this.priceClock = priceClock;
                    this.inner.Session.Insert(priceClock);
                }

                // The window changes at each broker's run and cutoff, and when the trading switch turns: only then do the rules
                // that read it fire.
                var isOn = this.factory.trading.IsOn;
                var window = new Trading.TradingWindowFact(Trading.TradingWindow.DayOf(now), minute, isOn && this.factory.schedule.IsAnyOpen(now)) { OpenBrokers = isOn ? this.factory.schedule.OpenAt(now) : [] };
                if (this.window is null)
                {
                    this.window = window;
                    this.inner.Session.Insert(window);
                }
                else if (!this.window.IsSameAs(window))
                {
                    this.inner.Session.Retract(this.window);
                    this.window = window;
                    this.inner.Session.Insert(window);
                }
            }

            private void KeepRankings()
            {
                var current = this.factory.rankings.Companies;
                if (ReferenceEquals(current, this.ranked))
                {
                    return;
                }

                this.inner.Session.RetractAll(this.ranked);
                this.inner.Session.InsertAll(current);
                this.ranked = current;
            }
        }
    }
}
