// <copyright file="AccountProposalRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Each tradable account's share of its portfolio's plan: what the order generator turns into orders.
    /// </summary>
    [Name("Orders.AccountProposal")]
    public sealed class AccountProposalRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            Governance governance = default!;
            PoolPlan plan = default!;
            this.When()
                .Match(() => governance, candidate => candidate.ModelId != null, candidate => candidate.GoverningPortfolioId != null)
                .Match(() => plan, candidate => candidate.PortfolioId == governance.GoverningPortfolioId);
            this.Then()
                .Yield(_ => plan.For(governance.AccountId));
        }
    }
}
