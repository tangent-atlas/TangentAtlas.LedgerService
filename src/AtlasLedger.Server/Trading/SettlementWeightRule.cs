// <copyright file="SettlementWeightRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using NRules.Fluent.Dsl;

    /// <summary>The settlement asset's actual weight: what the pool holds of it plus every settlement leg, over the pool's value.</summary>
    [Name("Trading.SettlementWeight")]
    public sealed class SettlementWeightRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            TradingAccount trading = default!;
            PoolValue pool = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionValue> held = default!;
            IEnumerable<Allocation> allocations = default!;

            this.When()
                .Match(() => trading)
                .Match(() => pool, candidate => candidate.PortfolioId == trading.PortfolioId, candidate => candidate.Currency == trading.Currency, candidate => candidate.Value > 0m)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => held, query => query.Match<PositionValue>(value => value.AssetId == trading.SettlementAssetId).Collect())
                .Query(() => allocations, query => query.Match<Allocation>(allocation => allocation.PortfolioId == trading.PortfolioId, allocation => allocation.SettlementAssetId == trading.SettlementAssetId).Collect());

            this.Then()
                .Yield(_ => new ActualWeight(trading.PortfolioId, trading.SettlementAssetId, trading.Currency, (held.Where(value => members.Any(member => member.AccountId == value.AccountId)).Sum(value => value.Value) + allocations.Sum(allocation => allocation.SettlementValue)) / pool.Value));
        }
    }
}
