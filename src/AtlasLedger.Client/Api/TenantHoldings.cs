// <copyright file="TenantHoldings.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A tenant's holdings, as the rules derived them from its events.
    /// </summary>
    /// <param name="AsOf">When the rules last ran.</param>
    /// <param name="Holdings">The holdings with any quantity, each valued in its account's currency.</param>
    /// <param name="Rates">Each published rate between currencies.</param>
    /// <param name="Accounts">Each account's totals.</param>
    /// <param name="Problems">Events left out of these holdings, and why.</param>
    public sealed record TenantHoldings(DateTimeOffset AsOf, IReadOnlyList<Holding> Holdings, IReadOnlyList<CurrencyRate> Rates, IReadOnlyList<AccountSummary> Accounts, IReadOnlyList<EventProblem> Problems);
}
