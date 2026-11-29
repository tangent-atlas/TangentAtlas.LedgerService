// <copyright file="OrderRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Portfolios;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;
    using CurrencyRate = AtlasLedger.Server.Holdings.CurrencyRate;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Each order's state, from its events: its broker orders, the broker's answers, cancel requests, and any replacement.
    /// </summary>
    [Name("Orders.State")]
    public sealed class OrderStateRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            OrderPlacedEvent order = default!;
            IEnumerable<OrderEvent> events = default!;
            IEnumerable<OrderReplacedEvent> replacements = default!;
            this.When()
                .Match(() => order)
                .Query(() => events, query => query.Match<OrderEvent>(item => item.OrderId == order.OrderId, item => !(item is OrderPlacedEvent)).Collect())
                .Query(() => replacements, query => query.Match<OrderReplacedEvent>(item => item.Replaces == order.OrderId).Collect());
            this.Then()
                .Yield(_ => OrderBook.State(order, events, replacements.OrderBy(OrderBook.ProcessingOrder).FirstOrDefault()));
        }
    }

    /// <summary>
    /// Posts an order's fills to its accounts' holdings, by the published allocation rule.  Derived from the fills, so
    /// nothing is written: the fills are the record.
    /// </summary>
    [Name("Orders.PostFills")]
    public sealed class PostFillsRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            OrderPlacedEvent order = default!;
            IEnumerable<ExecutionReportedEvent> fills = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<CashFact> cash = default!;
            this.When()
                .Match(() => order)
                .Query(() => fills, query => query.Match<ExecutionReportedEvent>(item => item.OrderId == order.OrderId).Collect())
                .Having(() => fills.Any())
                .Query(() => assets, query => query.Match<AssetFact>(item => order.Legs.Any(leg => leg.AssetId == item.AssetId)).Collect())
                .Query(() => cash, query => query.Match<CashFact>().Collect());
            this.Then()
                .Yield(_ => new PostedLines(
                    order.OrderId,
                    OrderBook.Lines(
                        order,
                        fills,
                        assets.ToDictionary(asset => asset.AssetId),
                        cash.GroupBy(item => item.CurrencyCode).ToDictionary(group => group.Key, group => group.First()))));
        }
    }

    /// <summary>
    /// The accounts each portfolio's model governs (<c>model-rules.md</c> rule 2), read-only included.
    /// </summary>
    [Name("Orders.Pool")]
    public sealed class ModelPoolRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<EdgeFact> edges = default!;
            IEnumerable<PortfolioFact> portfolios = default!;
            IEnumerable<AccountFact> accounts = default!;
            IEnumerable<RestrictionFact> restrictions = default!;
            ModelPool? pool = default;
            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Query(() => nodes, query => query.Match<NodeFact>(node => PortfolioTree.IsInTree(node.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Query(() => portfolios, query => query.Match<PortfolioFact>().Collect())
                .Query(() => accounts, query => query.Match<AccountFact>().Collect())
                .Query(() => restrictions, query => query.Match<RestrictionFact>().Collect())
                .Let(() => pool, () => PoolFor(portfolio, nodes, edges, portfolios, accounts, restrictions))
                .Having(() => pool != null);
            this.Then()
                .Yield(_ => pool!);
        }

        private static ModelPool? PoolFor(PortfolioFact portfolio, IEnumerable<NodeFact> nodes, IEnumerable<EdgeFact> edges, IEnumerable<PortfolioFact> portfolios, IEnumerable<AccountFact> accounts, IEnumerable<RestrictionFact> restrictions)
        {
            var tree = PortfolioTree.From(nodes, edges, portfolios, accounts);
            if (tree.PoolOf(portfolio.PortfolioId) is not { } pool)
            {
                return null;
            }

            var restricting = tree.RestrictingPortfoliosOf(pool);
            var restricted = restrictions
                .Where(restriction => restricting.Contains(restriction.PortfolioId))
                .Select(restriction => Rebalancing.RestrictionKey(restriction.Scheme, restriction.Code))
                .ToHashSet(StringComparer.Ordinal);
            return pool with { PrimaryAccountId = portfolio.PrimaryAccountId, Restricted = restricted };
        }
    }

    /// <summary>
    /// What each portfolio's model calls for now, kept current as prices, holdings, weights and orders change: a live
    /// network, not a job.  The 3:45 sweep turns it into orders.
    /// </summary>
    [Name("Orders.Propose")]
    [Priority(-100)]
    public sealed class ProposeRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            ModelPool pool = default!;
            ModelFact model = default!;
            ClockFact clock = default!;
            IEnumerable<WeightFact> weights = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<EffectivePrice> prices = default!;
            IEnumerable<OrderState> orders = default!;
            IEnumerable<CashShareSet> shares = default!;
            IEnumerable<SymbolFact> tickers = default!;
            IEnumerable<SymbolFact> symbols = default!;

            this.When()
                .Match(() => pool)
                .Match(() => model, candidate => candidate.ModelId == pool.ModelId, candidate => PortfolioRules.Trades(candidate))
                .Match(() => clock)
                .Query(() => weights, query => query.Match<WeightFact>(item => item.ModelId == model.ModelId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(item => pool.Members.Contains(item.AccountId)).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>().Collect())
                .Query(() => orders, query => query.Match<OrderState>().Collect())
                .Query(() => shares, query => query.Match<CashShareSet>(item => item.ModelId == model.ModelId).Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(item => item.Scheme == SymbolScheme.Ticker).Collect())
                .Query(() => symbols, query => query.Match<SymbolFact>().Collect());
            this.Then()
                .Yield(_ => Propose(pool, model, clock, weights, positions, assets, prices, orders, shares, tickers, symbols));
        }

        private static PoolPlan Propose(
            ModelPool pool,
            ModelFact model,
            ClockFact clock,
            IEnumerable<WeightFact> weights,
            IEnumerable<PositionState> positions,
            IEnumerable<AssetFact> assets,
            IEnumerable<EffectivePrice> prices,
            IEnumerable<OrderState> orders,
            IEnumerable<CashShareSet> shares,
            IEnumerable<SymbolFact> tickers,
            IEnumerable<SymbolFact> symbols)
        {
            // Under a volatility target each currency's weights apply to the share the thermostat invests in it; a currency
            // whose share can't be measured yet waits.
            IReadOnlyDictionary<string, decimal?>? invested = model.CashRule == CashRule.VolatilityTarget
                ? shares.FirstOrDefault()?.ByCurrency ?? new Dictionary<string, decimal?>()
                : null;
            // A restricted line is sold whatever its weight: zero if it has one, and taken out of the lines left as they are.
            var bySymbol = symbols.ToLookup(symbol => symbol.NodeId, symbol => (symbol.Scheme, symbol.Code));
            var lines = Rebalancing.UnweightedOf(weights, model.ModelId)
                .ToDictionary(assetId => assetId, _ => 1m);
            var unweighted = Rebalancing.WithoutRestricted(lines, pool.Restricted, bySymbol).Where(pair => pair.Value > 0m).Select(pair => pair.Key).ToHashSet();
            return Rebalancing.Plan(
                pool,
                Rebalancing.WithoutRestricted(Rebalancing.WeightsOf(weights, model.ModelId), pool.Restricted, bySymbol),
                invested,
                positions,
                assets.ToDictionary(asset => asset.AssetId),
                prices.ToDictionary(price => price.AssetId),
                tickers.GroupBy(symbol => symbol.NodeId).ToDictionary(group => group.Key, group => group.Min(symbol => symbol.Code)!),
                pool.Tradable.ToDictionary(accountId => accountId, accountId => Rebalancing.OpenQuantities(accountId, orders)),
                model.Band,
                Rebalancing.StartOf(Rebalancing.TradingDay(clock.Now)),
                unweighted);
        }
    }

    /// <summary>
    /// Each tradable account's share of its portfolio's plan: what the order generator turns into orders.
    /// </summary>
    [Name("Orders.AccountProposal")]
    public sealed class AccountProposalRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            Governance governance = default!;
            PoolPlan plan = default!;
            this.When()
                .Match(() => governance, candidate => candidate.ModelId != null, candidate => candidate.GoverningPortfolioId != null)
                .Match(() => plan, candidate => candidate.PortfolioId == governance.GoverningPortfolioId);
            this.Then()
                .Yield(_ => plan.For(governance.AccountId));
        }
    }

    /// <summary>
    /// Raises an alert on a portfolio whose model has targets that can't be reached (<c>model-rules.md</c> rule 5): the
    /// reachable part is still traded.
    /// </summary>
    [Name("ModelTargets.Raise")]
    public sealed class TargetsRaiseRule : Rule
    {
        /// <summary>The alert's rule name.</summary>
        public const string AlertRule = "ModelTargetsUnreachable";

        /// <inheritdoc/>
        public override void Define()
        {
            PoolPlan plan = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => plan, candidate => candidate.Flags.Count > 0)
                .Not<AlertFact>(alert => alert.NodeId == plan.PortfolioId, alert => alert.Rule == AlertRule);
            this.Then()
                .Do(_ => ComplianceRules.RaiseAlert(actions, plan.PortfolioId, AlertRule, AlertSeverity.Warning, "Some of a model's targets can't be reached.", string.Join(" ", plan.Flags)));
        }
    }

    /// <summary>
    /// Clears the alert when the targets can be reached again, or when what can't be reached has changed (the raise rule
    /// then raises it again in its new words).
    /// </summary>
    [Name("ModelTargets.Clear")]
    public sealed class TargetsClearRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AlertFact alert = default!;
            IEnumerable<PoolPlan> plans = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => alert, candidate => candidate.Rule == TargetsRaiseRule.AlertRule)
                .Query(() => plans, query => query.Match<PoolPlan>(item => item.PortfolioId == alert.NodeId).Collect())
                .Having(() => plans.FirstOrDefault() == null || string.Join(" ", plans.First().Flags) != alert.Detail);   // the particulars: the message is one plain sentence
            this.Then()
                .Do(_ => ComplianceRules.ClearAlert(actions, alert));
        }
    }
}
