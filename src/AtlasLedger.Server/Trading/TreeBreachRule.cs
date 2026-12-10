// <copyright file="TreeBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

    /// <summary>A node is in the wrong place in the portfolio tree.</summary>
    [Name("Breach.PortfolioTree")]
    public sealed class TreeBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            NodeFact node = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<EdgeFact> edges = default!;
            string? problem = default;
            this.When()
                .Match(() => node, candidate => PortfolioTree.IsInTree(candidate.NodeType), candidate => candidate.NodeStatus == NodeStatus.Active)
                .Query(() => nodes, query => query.Match<NodeFact>(item => PortfolioTree.IsInTree(item.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Let(() => problem, () => PortfolioTree.From(nodes, edges, Array.Empty<PortfolioFact>()).ProblemOf(node.NodeId))
                .Having(() => problem != null);
            this.Then()
                .Yield(_ => new Breach(PortfolioRules.TreeRule, node.NodeId, AlertSeverity.Error, "A portfolio isn't set up correctly.", problem));
        }
    }
}
