// <copyright file="EodhdSplit.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>A split as EODHD gave it.  Append-only: a correction is a new row.</summary>
    public sealed class EodhdSplit
    {
        /// <summary>Gets or sets EODHD's code for the listing.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code.</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets the day it took effect.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the ratio as EODHD writes it ("2.000000/1.000000": new shares for old).</summary>
        public string Ratio { get; set; } = string.Empty;

        /// <summary>Gets or sets a value indicating whether EODHD no longer has the split.</summary>
        public bool IsRemoved { get; set; }
    }
}
