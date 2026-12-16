// <copyright file="EodhdRate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>A rate for a day (the Treasury's 13-week bill), as the Treasury gave it.  Append-only.</summary>
    public sealed class EodhdRate
    {
        /// <summary>Gets or sets the series (TBILL-13W).</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets the day.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the rate, as a fraction a year (0.0405).</summary>
        public decimal Rate { get; set; }

        /// <summary>Gets or sets a value indicating whether the source no longer has it.</summary>
        public bool IsRemoved { get; set; }
    }
}
