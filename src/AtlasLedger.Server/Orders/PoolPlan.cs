// <copyright file="PoolPlan.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// What a portfolio's model calls for now: each tradable account's trades, and what can't be done.
    /// </summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="ModelId">Its model.</param>
    /// <param name="Accounts">Each tradable account's trades.</param>
    /// <param name="Flags">The targets that can't be reached, in words, in a fixed order; none when every target can be.</param>
    public sealed record PoolPlan(Guid PortfolioId, Guid ModelId, IReadOnlyList<ProposedAllocations> Accounts, IReadOnlyList<string> Flags)
    {
        /// <summary>An account's share of the plan.</summary>
        /// <param name="accountId">The account.</param>
        /// <returns>Its trades; none (not waiting) for an account the plan doesn't trade.</returns>
        public ProposedAllocations For(Guid accountId) =>
            this.Accounts.FirstOrDefault(account => account.AccountId == accountId) ?? new ProposedAllocations(accountId, this.ModelId, Array.Empty<PlannedTrade>(), false);
    }
}
