// <copyright file="MarketRows.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System.Collections.Generic;

    /// <summary>The rows of one fetch, of one kind (the others empty).</summary>
    public sealed record MarketRows(
        IReadOnlyList<DailyClose>? Closes = null,
        IReadOnlyList<CashDividend>? Dividends = null,
        IReadOnlyList<StockSplit>? Splits = null,
        IReadOnlyList<DailyRate>? Rates = null);
}
