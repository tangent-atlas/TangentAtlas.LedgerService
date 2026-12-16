// <copyright file="PoolMemberRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

    /// <summary>Derives each account's place in a model's pool from the portfolio tree.</summary>
    [Name("Trading.PoolMember")]
    public sealed class PoolMemberRule : Rule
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
            (Guid PortfolioId, Guid ModelId, bool IsTradable)? membership = default;

            this.When()
                .Match(() => account)
                .Query(() => nodes, query => query.Match<NodeFact>(node => PortfolioTree.IsInTree(node.NodeType)).Collect())
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Query(() => portfolios, query => query.Match<PortfolioFact>().Collect())
                .Query(() => accounts, query => query.Match<AccountFact>().Collect())
                .Query(() => models, query => query.Match<ModelFact>().Collect())
                .Let(() => membership, () => PortfolioTree.From(nodes, edges, portfolios, accounts, models).MembershipOf(account.AccountId))
                .Having(() => membership != null);

            this.Then()
                .Yield(_ => new PoolMember(membership!.Value.PortfolioId, membership.Value.ModelId, account.AccountId, membership.Value.IsTradable));
        }
    }
}
