// <copyright file="TreeClearRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Clears a tree alert once the node's place is sound, or says something else is wrong now (the raise rule then raises
    /// it again, with the new problem).
    /// </summary>
    [Name("PortfolioTree.Clear")]
    public sealed class TreeClearRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AlertFact alert = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<EdgeFact> edges = default!;
            string? problem = default;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => alert, candidate => candidate.Rule == PortfolioRules.TreeRule)
                .Query(() => nodes, query => query.Match<NodeFact>(item => PortfolioTree.IsInTree(item.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Let(() => problem, () => PortfolioTree.From(nodes, edges, Array.Empty<PortfolioFact>()).ProblemOf(alert.NodeId))
                .Having(() => problem != alert.Detail);   // the particulars: the message is the same plain sentence for every problem
            this.Then()
                .Do(_ => ComplianceRules.ClearAlert(actions, alert));
        }
    }
}
