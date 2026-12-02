// <copyright file="PortfolioHistory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Accounting
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using AccountDay = AtlasLedger.Server.Holdings.AccountDay;

    /// <summary>
    /// A portfolio's history and statistics: its days (the combined value and flows of the accounts beneath it on each day)
    /// and the statistics measured from them, exactly as an account's are.
    /// </summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="Days">Its days, oldest first.</param>
    /// <param name="Statistics">Its statistics (their <c>AccountId</c> is the portfolio's).</param>
    /// <param name="Currency">The currency it is measured in.</param>
    public sealed record PortfolioHistory(Guid PortfolioId, IReadOnlyList<AccountDay> Days, AccountStatistics Statistics, string Currency = CurrencyCode.UnitedStatesDollar);
}
