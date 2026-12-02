// <copyright file="ProposeRule.cs" company="Tangent Atlas">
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
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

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
}
