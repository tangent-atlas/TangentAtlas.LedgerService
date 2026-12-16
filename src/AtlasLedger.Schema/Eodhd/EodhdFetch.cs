// <copyright file="EodhdFetch.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>One request to EODHD (or the Treasury): what it asked, what it cost, what it added.  The gap check reads it.</summary>
    public sealed class EodhdFetch
    {
        /// <summary>Gets or sets the endpoint ("eod-bulk-last-day").</summary>
        public string Endpoint { get; set; } = string.Empty;

        /// <summary>Gets or sets the path and query, without the token.</summary>
        public string Request { get; set; } = string.Empty;

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the market day a bulk file covers; null for other requests.</summary>
        public DateOnly? Day { get; set; }

        /// <summary>Gets or sets the API calls EODHD counts for it.</summary>
        public int Calls { get; set; }

        /// <summary>Gets or sets the rows it returned.</summary>
        public int Rows { get; set; }

        /// <summary>Gets or sets the rows it added to the archive (new or changed).</summary>
        public int Added { get; set; }

        /// <summary>Gets or sets how it ended.</summary>
        public EodhdFetchOutcome Outcome { get; set; }

        /// <summary>Gets or sets why it failed, if it did.</summary>
        public string? Message { get; set; }
    }
}
