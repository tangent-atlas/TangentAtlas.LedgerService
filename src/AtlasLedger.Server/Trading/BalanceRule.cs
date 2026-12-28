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
    /// whole shares, at the latest price in the price table, whatever its time (founder, December 24).  It fires whenever the
    /// target, the price, the pool's value, the holdings or the open orders change.  A price's age is never its concern: stale
    /// prices are an alert (<see cref="StalePricesBreachRule"/>).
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
            Reach reach = default!;
            AssetFact asset = default!;
            EffectivePrice price = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<OrderState> orders = default!;
            IEnumerable<TradeAllocationFact> failed = default!;
            Balance? balance = default;

            this.When()
                .Query(() => target, query => query.Match<TargetSet>().SelectMany(set => set.Targets))
                .Match(() => trading, candidate => candidate.PortfolioId == target.PortfolioId, candidate => candidate.Currency == target.Currency)
                .Match(() => pool, candidate => candidate.PortfolioId == target.PortfolioId, candidate => candidate.Currency == target.Currency)
                .Match(() => reach, candidate => candidate.PortfolioId == target.PortfolioId, candidate => candidate.Currency == target.Currency)
                .Match(() => asset, candidate => candidate.AssetId == target.AssetId)
                .Match(() => price, candidate => candidate.AssetId == target.AssetId, candidate => candidate.Source == PriceSource.Market)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == target.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.AssetId == target.AssetId).Collect())
                .Query(() => orders, query => query.Match<OrderState>(order => order.Legs.Any(leg => leg.AssetId == target.AssetId)).Collect())
                .Query(() => failed, query => query.Match<TradeAllocationFact>(stored => stored.PortfolioId == target.PortfolioId, stored => stored.AssetId == target.AssetId, stored => stored.Status == TradeAllocationStatus.Failed).Collect())
                .Let(() => balance, () => Balancing.Of(target, trading, pool.Value, price.Price * asset.QuantityFactor * asset.PriceFactor, positions.Where(position => members.Any(member => member.AccountId == position.AccountId)), orders, failed.Sum(PortfolioRuns.RemainingOf), reach))
                .Having(() => balance != null);

            this.Then()
                .Yield(_ => balance!);
        }
    }
}
