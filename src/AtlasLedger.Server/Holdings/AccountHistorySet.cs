// <copyright file="AccountHistorySet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// An account's books in each currency it has held (<c>currency-design.md</c>): an account has no currency of its own, so
    /// what it holds in each currency is measured on its own, never converted.  And the dividends and splits due to it, once.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Histories">Its history in each currency, in order of currency.</param>
    /// <param name="Due">The corporate actions due to it (a Play Money account's only).</param>
    public sealed record AccountHistorySet(Guid AccountId, IReadOnlyList<AccountHistory> Histories, IReadOnlyList<CorporateActionDue> Due);
}
