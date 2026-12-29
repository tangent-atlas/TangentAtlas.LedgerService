// <copyright file="ReachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>Derives how much of a pool's targets in a currency its trading account can pay for (<see cref="Reach"/>).</summary>
    [Name("Trading.Reach")]
    public sealed class ReachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            TargetSet targets = default!;
            TradingAccount trading = default!;
            PoolValue pool = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionValue> values = default!;
            IEnumerable<CashFact> cash = default!;

            this.When()
                .Match(() => targets)
                .Match(() => trading, candidate => candidate.PortfolioId == targets.PortfolioId, candidate => candidate.Currency == targets.Currency)
                .Match(() => pool, candidate => candidate.PortfolioId == targets.PortfolioId, candidate => candidate.Currency == targets.Currency)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == targets.PortfolioId).Collect())
                .Query(() => values, query => query.Match<PositionValue>(value => value.Currency == targets.Currency).Collect())
                .Query(() => cash, query => query.Match<CashFact>().Collect());

            this.Then()
                .Yield(_ => Reach.Of(targets, trading, pool.Value, values.Where(value => members.Any(member => member.AccountId == value.AccountId)), cash.Select(item => item.AssetId).ToHashSet()));
        }
    }
}
