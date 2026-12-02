// <copyright file="HoldingsDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A tenant's holdings and prices at the end of the last rules cycle.
    /// </summary>
    /// <param name="AsOf">When the rules last ran.</param>
    /// <param name="Holdings">The holdings with any quantity (zero holdings are left out), each valued in its account's
    /// currency.</param>
    /// <param name="Prices">Each priced asset's effective price.</param>
    /// <param name="Rates">Each published rate between currencies.</param>
    /// <param name="Accounts">Each account's totals.</param>
    /// <param name="Problems">Events left out of these holdings, and why.</param>
    public sealed record HoldingsDto(DateTimeOffset AsOf, IReadOnlyList<HoldingDto> Holdings, IReadOnlyList<EffectivePrice> Prices, IReadOnlyList<CurrencyRate> Rates, IReadOnlyList<AccountSummaryDto> Accounts, IReadOnlyList<EventProblem> Problems);
}
