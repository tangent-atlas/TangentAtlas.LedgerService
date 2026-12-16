// <copyright file="GovernanceRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Each account's governance: which portfolio's model governs it, and its book (<see cref="PortfolioTree"/>).
    /// </summary>
    [Name("Portfolios.Governance")]
    public sealed class GovernanceRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountFact account = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<EdgeFact> edges = default!;
            IEnumerable<PortfolioFact> portfolios = default!;
            IEnumerable<AccountFact> accounts = default!;
            IEnumerable<ModelFact> models = default!;
            this.When()
                .Match(() => account)
                .Query(() => nodes, query => query.Match<NodeFact>(node => PortfolioTree.IsInTree(node.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Query(() => portfolios, query => query.Match<PortfolioFact>().Collect())
                .Query(() => accounts, query => query.Match<AccountFact>().Collect())
                .Query(() => models, query => query.Match<ModelFact>().Collect());
            this.Then()
                .Yield(_ => PortfolioTree.From(nodes, edges, portfolios, accounts, models).GovernanceOf(account.AccountId));
        }
    }
}
