// <copyright file="EodhdDividend.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>A cash dividend as EODHD gave it.  Append-only: a correction is a new row.</summary>
    public sealed class EodhdDividend
    {
        /// <summary>Gets or sets EODHD's code for the listing.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code.</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets the ex-dividend day.</summary>
        public DateOnly ExDate { get; set; }

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the amount a share, adjusted for later splits (EODHD's "value").</summary>
        public decimal Value { get; set; }

        /// <summary>Gets or sets the amount a share as declared (EODHD's "unadjustedValue").</summary>
        public decimal UnadjustedValue { get; set; }

        /// <summary>Gets or sets the currency.</summary>
        public string Currency { get; set; } = string.Empty;

        /// <summary>Gets or sets the day it was declared, if given.</summary>
        public DateOnly? DeclarationDate { get; set; }

        /// <summary>Gets or sets the record day, if given.</summary>
        public DateOnly? RecordDate { get; set; }

        /// <summary>Gets or sets the payment day, if given.</summary>
        public DateOnly? PaymentDate { get; set; }

        /// <summary>Gets or sets EODHD's period ("Quarterly"), if given.</summary>
        public string? Period { get; set; }

        /// <summary>Gets or sets a value indicating whether EODHD no longer has the dividend.</summary>
        public bool IsRemoved { get; set; }
    }
}
