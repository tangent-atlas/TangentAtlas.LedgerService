// <copyright file="ModelPoolRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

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
}
