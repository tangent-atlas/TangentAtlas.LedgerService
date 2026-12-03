// <copyright file="MarketVendorAnswer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>
    /// A market-data vendor's answer to one request, as it came, compressed, with the moment it was fetched (founder,
    /// December 2: "store the raw data … it is much more expensive to keep using EOD tokens to load the data repeatedly").
    /// The ranking reads these first and asks the vendor only for what isn't here or has gone stale, so a rerun costs almost
    /// nothing.  Every answer is kept, so a ranking can be rebuilt exactly as it was made and a vendor's later restatement
    /// can be seen.  Public data licensed to Tangent Atlas, the same for every tenant, so no <c>TenantId</c>; the request
    /// never carries the vendor's token.
    /// </summary>
    public sealed class MarketVendorAnswer
    {
        /// <summary>Gets or sets the vendor ("EODHD").</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Gets or sets the request: the path and its query, without the token ("fundamentals/AAPL.US?filter=General").</summary>
        public string Request { get; set; } = string.Empty;

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the answer's body, gzip-compressed; the JSON <c>null</c> when the vendor had nothing (404).</summary>
        public byte[] Body { get; set; } = [];
    }
}
