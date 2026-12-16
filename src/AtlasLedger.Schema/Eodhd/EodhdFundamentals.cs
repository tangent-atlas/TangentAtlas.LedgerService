// <copyright file="EodhdFundamentals.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>
    /// A company's fundamentals answer, as it came (gzip-compressed), with the sections asked for.  Kept whole because the
    /// ranking's reading of it changes; added only when the answer differs from the last one kept.
    /// </summary>
    public sealed class EodhdFundamentals
    {
        /// <summary>Gets or sets EODHD's code for the listing.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code.</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets when it was fetched (UTC).</summary>
        public DateTime FetchedAt { get; set; }

        /// <summary>Gets or sets the sections asked for (EODHD's filter: "General,outstandingShares,SharesStats").</summary>
        public string Sections { get; set; } = string.Empty;

        /// <summary>Gets or sets the SHA-256 of the answer as it came, to tell whether it changed.</summary>
        public byte[] BodyHash { get; set; } = [];

        /// <summary>Gets or sets the answer, gzip-compressed.</summary>
        public byte[] Body { get; set; } = [];
    }
}
