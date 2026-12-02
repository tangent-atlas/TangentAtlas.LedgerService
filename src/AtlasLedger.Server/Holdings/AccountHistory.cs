// <copyright file="AccountHistory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>
    /// An account's history, day by day at each close, its statistics, and the corporate actions it is owed: derived by the
    /// rules from its posted lines and the closes, never stored.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Days">Each market day from its first activity through the latest close loaded.</param>
    /// <param name="Statistics">The statistics.</param>
    /// <param name="Due">The corporate actions owed (paper accounts only).</param>
    /// <param name="Currency">The currency it is measured in: the currency of the cash the account holds.</param>
    public sealed record AccountHistory(Guid AccountId, IReadOnlyList<AccountDay> Days, AccountStatistics Statistics, IReadOnlyList<CorporateActionDue> Due, string Currency = CurrencyCode.UnitedStatesDollar);
}
