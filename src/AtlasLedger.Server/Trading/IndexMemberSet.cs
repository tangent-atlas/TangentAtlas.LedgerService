// <copyright file="IndexMemberSet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A personal index's members for a portfolio: the ranking's first N companies not restricted, weighted by market value at the rebalance.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Members">The members, from the largest.</param>
    /// <param name="RebalanceDay">The ranking's rebalance day: every holding is traded to its weight at that close.</param>
    public sealed record IndexMemberSet(Guid PortfolioId, IReadOnlyList<IndexMember> Members, DateOnly? RebalanceDay = null)
    {
        /// <summary>
        /// Gets the restricted companies the index passed over: never held, but known, so they have a price to follow (founder,
        /// December 24).
        /// </summary>
        public IReadOnlyList<IndexMember> PassedOver { get; init; } = [];

        /// <summary>
        /// Gets the companies left out because their ticker already names another company in the household; the next in rank
        /// takes each one's place, and a breach says so.
        /// </summary>
        public IReadOnlyList<IndexMember> Taken { get; init; } = [];
    }
}
