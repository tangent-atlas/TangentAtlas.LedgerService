// <copyright file="ArchivedBar.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>A listing's bar for a market day, as EODHD gave it (eodhd.DailyBar).</summary>
    /// <param name="Code">EODHD's code (AAPL).</param>
    /// <param name="Exchange">EODHD's exchange (US).</param>
    /// <param name="Date">The market day.</param>
    /// <param name="Open">The open.</param>
    /// <param name="High">The high.</param>
    /// <param name="Low">The low.</param>
    /// <param name="Close">The close, as traded that day.</param>
    /// <param name="AdjustedClose">EODHD's adjusted close.</param>
    /// <param name="Volume">The shares traded.</param>
    public sealed record ArchivedBar(string Code, string Exchange, DateOnly Date, decimal Open, decimal High, decimal Low, decimal Close, decimal AdjustedClose, long Volume);
}
