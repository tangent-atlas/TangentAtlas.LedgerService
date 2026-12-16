// <copyright file="EodhdShareCount.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>Shares outstanding at a period's end, read from a company's fundamentals.  Append-only: a restatement is a new row.</summary>
    public sealed class EodhdShareCount
    {
        /// <summary>Gets or sets EODHD's code for the listing.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code.</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets the period's last day.</summary>
        public DateOnly PeriodEnd { get; set; }

        /// <summary>Gets or sets the kind of period.</summary>
        public EodhdPeriod Period { get; set; }

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the shares outstanding.</summary>
        public decimal Shares { get; set; }

        /// <summary>Gets or sets a value indicating whether EODHD no longer reports it.</summary>
        public bool IsRemoved { get; set; }
    }
}
