// <copyright file="EodhdDailyBar.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>A listing's bar for a market day, as EODHD gave it (not adjusted; its adjusted close beside it).  Append-only: a correction is a new row.</summary>
    public sealed class EodhdDailyBar
    {
        /// <summary>Gets or sets EODHD's code for the listing (AAPL).</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code (US).</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets the market day.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the open.</summary>
        public decimal Open { get; set; }

        /// <summary>Gets or sets the high.</summary>
        public decimal High { get; set; }

        /// <summary>Gets or sets the low.</summary>
        public decimal Low { get; set; }

        /// <summary>Gets or sets the close, as traded that day.</summary>
        public decimal Close { get; set; }

        /// <summary>Gets or sets EODHD's adjusted close (splits and dividends).</summary>
        public decimal AdjustedClose { get; set; }

        /// <summary>Gets or sets the shares traded.</summary>
        public long Volume { get; set; }

        /// <summary>Gets or sets a value indicating whether EODHD no longer has the bar (a whole series fetched again without it).</summary>
        public bool IsRemoved { get; set; }
    }
}
