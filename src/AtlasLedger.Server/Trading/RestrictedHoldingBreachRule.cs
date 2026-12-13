// <copyright file="RestrictedHoldingBreachRule.cs" company="Tangent Atlas">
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
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>A restricted company is held somewhere in the pool.</summary>
    [Name("Breach.RestrictedHolding")]
    public sealed class RestrictedHoldingBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            RestrictedSet restricted = default!;
            IGrouping<Guid, PositionState> holding = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<SymbolFact> tickers = default!;
            string? code = default;
            this.When()
                .Match(() => restricted, candidate => candidate.Keys.Count > 0)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == restricted.PortfolioId).Collect())
                .Query(() => holding, query => query.Match<PositionState>(position => position.Quantity != 0m).GroupBy(position => position.AssetId))
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.NodeId == holding.Key, symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Let(() => code, () => tickers.Where(symbol => restricted.Keys.Contains(RestrictedSetRule.KeyOf(symbol.Scheme, symbol.Code))).Select(symbol => symbol.Code).Min())
                .Having(() => code != null && holding.Any(position => members.Any(member => member.AccountId == position.AccountId)));
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.RestrictedHolding, holding.Key), restricted.PortfolioId, AlertSeverity.Warning, $"It holds {code}, which it restricts.", $"{code} is restricted and held in the portfolio; a tradable holding is sold by its target of zero, and one in an account the model doesn't trade stays until it is sold there."));
        }
    }
}
