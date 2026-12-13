// <copyright file="BalanceRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Orders;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// The balancing rule (state-machine design §4), one per portfolio and asset: how far the asset is from its target in
    /// whole shares.  It fires whenever the target, the price, the pool's value, the holdings or the open orders change, and
    /// only on a current pool and an asset with a quote from the current market day (on a weekend, Friday's close; on a
    /// market day, that day's quotes: never last night's close at the run).
    /// </summary>
    [Name("Trading.Balance")]
    public sealed class BalanceRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            TargetWeight target = default!;
            TradingAccount trading = default!;
            PoolValue pool = default!;
            AssetFact asset = default!;
            EffectivePrice price = default!;
            TradingWindowFact window = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<OrderState> orders = default!;
            IEnumerable<TradeAllocationFact> failed = default!;
            Balance? balance = default;

            this.When()
                .Query(() => target, query => query.Match<TargetSet>().SelectMany(set => set.Targets))
                .Match(() => trading, candidate => candidate.PortfolioId == target.PortfolioId, candidate => candidate.Currency == target.Currency)
                .Match(() => pool, candidate => candidate.PortfolioId == target.PortfolioId, candidate => candidate.Currency == target.Currency, candidate => candidate.IsCurrent)
                .Match(() => asset, candidate => candidate.AssetId == target.AssetId)
                .Match(() => window)
                .Match(() => price, candidate => candidate.AssetId == target.AssetId, candidate => candidate.Source == PriceSource.Market, candidate => candidate.AsOf >= TradingWindow.StartOf(TradingWindow.MarketDayOf(window.TradingDay)))
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == target.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.AssetId == target.AssetId).Collect())
                .Query(() => orders, query => query.Match<OrderState>(order => order.Legs.Any(leg => leg.AssetId == target.AssetId)).Collect())
                .Query(() => failed, query => query.Match<TradeAllocationFact>(stored => stored.PortfolioId == target.PortfolioId, stored => stored.AssetId == target.AssetId, stored => stored.Status == TradeAllocationStatus.Failed).Collect())
                .Let(() => balance, () => Balancing.Of(target, trading, pool.Value, price.Price * asset.QuantityFactor * asset.PriceFactor, positions.Where(position => members.Any(member => member.AccountId == position.AccountId)), orders, failed.Sum(PortfolioRuns.RemainingOf)))
                .Having(() => balance != null);

            this.Then()
                .Yield(_ => balance!);
        }
    }
}
