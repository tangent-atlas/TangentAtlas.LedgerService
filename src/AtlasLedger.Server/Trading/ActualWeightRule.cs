// <copyright file="ActualWeightRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An asset's actual weight: what the pool holds of it plus its open allocations, over the pool's value.  The same rule
    /// for stocks and the reserve; the settlement asset's has its own rule, counting every settlement leg.
    /// </summary>
    [Name("Trading.ActualWeight")]
    public sealed class ActualWeightRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            Balance balance = default!;
            PoolValue pool = default!;
            IEnumerable<Allocation> allocations = default!;

            this.When()
                .Match(() => balance)
                .Match(() => pool, candidate => candidate.PortfolioId == balance.PortfolioId, candidate => candidate.Currency == balance.Currency, candidate => candidate.Value > 0m)
                .Query(() => allocations, query => query.Match<Allocation>(allocation => allocation.PortfolioId == balance.PortfolioId, allocation => allocation.AssetId == balance.AssetId).Collect());

            this.Then()
                .Yield(_ => new ActualWeight(balance.PortfolioId, balance.AssetId, balance.Currency, ((balance.Held * balance.Unit) + allocations.Sum(allocation => allocation.Value)) / pool.Value));
        }
    }
}
