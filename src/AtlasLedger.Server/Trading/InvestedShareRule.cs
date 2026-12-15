// <copyright file="InvestedShareRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Orders;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// The thermostat's decision (pre-registration §20): the measure against the share of the pool in stocks now.  Past the
    /// two-point band, the targets use the measure and every holding is traded to it; inside it, the share is left where it
    /// drifted and a holding is traded back only past its own band.  On a rebalance day every holding is traded to its new
    /// weight at the share settled.  Nothing is remembered: the share held is the holdings' own, with what unfinished orders
    /// will still buy or sell, so a trade already decided isn't decided again while its orders fill.
    /// </summary>
    [Name("Trading.InvestedShare")]
    public sealed class InvestedShareRule : Rule
    {
        /// <summary>The share decided.</summary>
        /// <param name="measure">The thermostat's measure.</param>
        /// <param name="pool">The pool's value in the currency.</param>
        /// <param name="stocks">The value of the pool's stocks in the currency (not cash, not the reserve asset).</param>
        /// <param name="isRebalanceDay">Whether the ranking's rebalance day is due (today, before its close).</param>
        /// <returns>The invested share.</returns>
        public static InvestedShare Decide(InvestedShare measure, decimal pool, decimal stocks, bool isRebalanceDay)
        {
            ArgumentNullException.ThrowIfNull(measure);
            if (measure.Share is not { } measured)
            {
                return measure with { Measured = null };
            }

            if (pool <= 0m)
            {
                return measure with { Measured = measured, TradeAll = true };
            }

            var held = Math.Round(stocks / pool, 6, MidpointRounding.ToEven);
            var (share, tradeAll) = Thermostat.Settle(measured, held);
            return measure with { Share = share, Measured = measured, Held = held, TradeAll = tradeAll || isRebalanceDay };
        }

        /// <summary>The value of the pool's stocks in a currency.</summary>
        /// <param name="positions">Positions' values.</param>
        /// <param name="members">The pool's accounts.</param>
        /// <param name="cash">The cash assets.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset.</param>
        /// <returns>The value.</returns>
        public static decimal StocksOf(IEnumerable<PositionValue> positions, IEnumerable<PoolMember> members, IEnumerable<AssetFact> cash, Guid? reserveAssetId)
        {
            var accounts = members.Select(member => member.AccountId).ToHashSet();
            var notStocks = cash.Select(asset => asset.AssetId).ToHashSet();
            return positions.Where(position => accounts.Contains(position.AccountId) && !notStocks.Contains(position.AssetId) && position.AssetId != reserveAssetId).Sum(position => position.Value);
        }

        /// <summary>
        /// The value of the stocks unfinished orders will still buy (positive) or sell (negative) for the pool in a currency, at
        /// the price the balancing rule uses (price × quantity factor × price factor).  A stock without a market price counts
        /// nothing.
        /// </summary>
        /// <param name="orders">The tenant's orders.</param>
        /// <param name="members">The pool's accounts.</param>
        /// <param name="assets">The assets quoted in the currency.</param>
        /// <param name="prices">Market prices.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset.</param>
        /// <returns>The value.</returns>
        public static decimal OnOrderOf(IEnumerable<OrderState> orders, IEnumerable<PoolMember> members, IEnumerable<AssetFact> assets, IEnumerable<EffectivePrice> prices, Guid? reserveAssetId)
        {
            var accounts = members.Select(member => member.AccountId).ToHashSet();
            var stocks = assets.Where(asset => asset.AssetType != AssetType.Cash && asset.AssetId != reserveAssetId).ToDictionary(asset => asset.AssetId);
            var latest = prices.GroupBy(price => price.AssetId).ToDictionary(group => group.Key, group => group.MaxBy(price => price.AsOf)!.Price);
            return orders
                .Where(order => !order.IsFinished)
                .SelectMany(order => order.Legs)
                .Where(leg => stocks.ContainsKey(leg.AssetId) && latest.ContainsKey(leg.AssetId))
                .Sum(leg =>
                {
                    var asset = stocks[leg.AssetId];
                    var remaining = leg.Allocations.Where(allocation => accounts.Contains(allocation.AccountId)).Sum(allocation => allocation.Remaining);
                    return (leg.Side == OrderSide.Buy ? 1m : -1m) * remaining * latest[leg.AssetId] * asset.QuantityFactor * asset.PriceFactor;
                });
        }

        /// <summary>
        /// The value of the stocks failed trades not yet cleared still stand for (state-machine design §15), at the market price:
        /// counted as if traded, so the share isn't decided again around them until the person clears them.
        /// </summary>
        /// <param name="failed">The failed stored allocations.</param>
        /// <param name="assets">The assets quoted in the currency.</param>
        /// <param name="prices">Market prices.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset.</param>
        /// <returns>The value.</returns>
        public static decimal HeldBackOf(IEnumerable<TradeAllocationFact> failed, IEnumerable<AssetFact> assets, IEnumerable<EffectivePrice> prices, Guid? reserveAssetId)
        {
            var stocks = assets.Where(asset => asset.AssetType != AssetType.Cash && asset.AssetId != reserveAssetId).ToDictionary(asset => asset.AssetId);
            var latest = prices.GroupBy(price => price.AssetId).ToDictionary(group => group.Key, group => group.MaxBy(price => price.AsOf)!.Price);
            return failed
                .Where(stored => stocks.ContainsKey(stored.AssetId) && latest.ContainsKey(stored.AssetId))
                .Sum(stored => PortfolioRuns.RemainingOf(stored) * latest[stored.AssetId] * stocks[stored.AssetId].QuantityFactor * stocks[stored.AssetId].PriceFactor);
        }

        /// <inheritdoc/>
        public override void Define()
        {
            ThermostatMeasure measure = default!;
            PortfolioFact portfolio = default!;
            IndexMemberSet set = default!;
            PoolValue pool = default!;
            TradingWindowFact window = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionValue> positions = default!;
            IEnumerable<AssetFact> cash = default!;
            IEnumerable<AssetFact> quoted = default!;
            IEnumerable<OrderState> orders = default!;
            IEnumerable<EffectivePrice> prices = default!;
            IEnumerable<TradeAllocationFact> failed = default!;

            this.When()
                .Match(() => measure)
                .Match(() => portfolio, candidate => candidate.PortfolioId == measure.Share.PortfolioId)
                .Match(() => set, candidate => candidate.PortfolioId == measure.Share.PortfolioId)
                .Match(() => pool, candidate => candidate.PortfolioId == measure.Share.PortfolioId, candidate => candidate.Currency == measure.Share.Currency)
                .Match(() => window)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == measure.Share.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionValue>(position => position.Currency == measure.Share.Currency).Collect())
                .Query(() => cash, query => query.Match<AssetFact>(asset => asset.AssetType == AssetType.Cash).Collect())
                .Query(() => quoted, query => query.Match<AssetFact>(asset => asset.QuoteCurrency == measure.Share.Currency).Collect())
                .Query(() => orders, query => query.Match<OrderState>(order => !order.IsFinished).Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>(price => price.Source == PriceSource.Market, price => price.Currency == measure.Share.Currency).Collect())
                .Query(() => failed, query => query.Match<TradeAllocationFact>(stored => stored.PortfolioId == measure.Share.PortfolioId, stored => stored.Currency == measure.Share.Currency, stored => stored.Status == TradeAllocationStatus.Failed).Collect());

            this.Then()
                .Yield(_ => Decide(
                    measure.Share,
                    pool.Value,
                    StocksOf(positions, members, cash, portfolio.ReserveAssetId) + OnOrderOf(orders, members, quoted, prices, portfolio.ReserveAssetId) + HeldBackOf(failed, quoted, prices, portfolio.ReserveAssetId),
                    TradingWindow.IsRebalanceDue(set.RebalanceDay, window.Now)));
        }
    }
}
