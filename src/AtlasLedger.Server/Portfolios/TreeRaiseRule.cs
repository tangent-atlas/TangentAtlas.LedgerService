// <copyright file="TreeRaiseRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Raises an alert on a node whose place in the tree is wrong (<see cref="PortfolioTree.ProblemOf"/>).
    /// </summary>
    [Name("PortfolioTree.Raise")]
    public sealed class TreeRaiseRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            NodeFact node = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<EdgeFact> edges = default!;
            string? problem = default;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => node, candidate => PortfolioTree.IsInTree(candidate.NodeType), candidate => candidate.NodeStatus == NodeStatus.Active)
                .Query(() => nodes, query => query.Match<NodeFact>(item => PortfolioTree.IsInTree(item.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Let(() => problem, () => PortfolioTree.From(nodes, edges, Array.Empty<PortfolioFact>()).ProblemOf(node.NodeId))
                .Having(() => problem != null)
                .Not<AlertFact>(alert => alert.NodeId == node.NodeId, alert => alert.Rule == PortfolioRules.TreeRule);
            this.Then()
                .Do(_ => ComplianceRules.RaiseAlert(actions, node.NodeId, PortfolioRules.TreeRule, AlertSeverity.Error, "A portfolio isn't set up correctly.", problem!));
        }
    }
}
