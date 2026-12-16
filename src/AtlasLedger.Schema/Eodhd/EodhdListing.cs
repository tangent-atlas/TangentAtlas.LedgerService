// <copyright file="EodhdListing.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>A listing in EODHD's symbol list for an exchange, active or delisted.  Append-only: a change is a new row.</summary>
    public sealed class EodhdListing
    {
        /// <summary>Gets or sets EODHD's code for the listing.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code (US).</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the venue EODHD names (NASDAQ, NYSE).</summary>
        public string Venue { get; set; } = string.Empty;

        /// <summary>Gets or sets the country EODHD names.</summary>
        public string Country { get; set; } = string.Empty;

        /// <summary>Gets or sets the currency.</summary>
        public string Currency { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's type ("Common Stock", "ETF").</summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>Gets or sets the ISIN, if given.</summary>
        public string? Isin { get; set; }

        /// <summary>Gets or sets a value indicating whether it is on EODHD's delisted list.</summary>
        public bool IsDelisted { get; set; }

        /// <summary>Gets or sets a value indicating whether it is on neither list any more.</summary>
        public bool IsRemoved { get; set; }
    }
}
