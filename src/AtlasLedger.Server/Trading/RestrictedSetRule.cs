// <copyright file="RestrictedSetRule.cs" company="Tangent Atlas">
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
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

    /// <summary>Derives the companies a portfolio's model may not hold, accumulated down the tree.</summary>
    [Name("Trading.RestrictedSet")]
    public sealed class RestrictedSetRule : Rule
    {
        /// <summary>A restriction's key: its scheme and its code, trimmed and in capitals.</summary>
        /// <param name="scheme">The scheme (Ticker).</param>
        /// <param name="code">The code.</param>
        /// <returns>The key.</returns>
        public static string KeyOf(string scheme, string code)
        {
            ArgumentNullException.ThrowIfNull(scheme);
            ArgumentNullException.ThrowIfNull(code);
            return $"{scheme}|{code.Trim().ToUpperInvariant()}";
        }

        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<EdgeFact> edges = default!;
            IEnumerable<PortfolioFact> portfolios = default!;
            IEnumerable<RestrictionFact> restrictions = default!;

            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Match(() => model, candidate => candidate.ModelId == portfolio.ModelId, candidate => candidate.ModelKind != ModelKind.Manual)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == portfolio.PortfolioId).Collect())
                .Query(() => nodes, query => query.Match<NodeFact>(node => PortfolioTree.IsInTree(node.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Query(() => portfolios, query => query.Match<PortfolioFact>().Collect())
                .Query(() => restrictions, query => query.Match<RestrictionFact>().Collect());

            this.Then()
                .Yield(_ => KeysFor(portfolio.PortfolioId, members, nodes, edges, portfolios, restrictions));
        }

        private static RestrictedSet KeysFor(Guid portfolioId, IEnumerable<PoolMember> members, IEnumerable<NodeFact> nodes, IEnumerable<EdgeFact> edges, IEnumerable<PortfolioFact> portfolios, IEnumerable<RestrictionFact> restrictions)
        {
            var restricting = PortfolioTree.From(nodes, edges, portfolios).RestrictingPortfoliosOf(portfolioId, members.Select(member => member.AccountId));
            return new RestrictedSet(
                portfolioId,
                restrictions.Where(restriction => restricting.Contains(restriction.PortfolioId)).Select(restriction => KeyOf(restriction.Scheme, restriction.Code)).ToHashSet(StringComparer.Ordinal));
        }
    }
}
