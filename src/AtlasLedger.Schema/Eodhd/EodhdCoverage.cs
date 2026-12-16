// <copyright file="EodhdCoverage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;

    /// <summary>What has been asked of a listing's series: the days its last whole or partial fetches covered, and when.</summary>
    public sealed class EodhdCoverage
    {
        /// <summary>Gets or sets the series.</summary>
        public EodhdSeries Series { get; set; }

        /// <summary>Gets or sets EODHD's code for the listing (or the rate's series).</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets EODHD's exchange code (empty for a rate).</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets the first day asked for.</summary>
        public DateOnly From { get; set; }

        /// <summary>Gets or sets the last day asked for.</summary>
        public DateOnly Through { get; set; }

        /// <summary>Gets or sets when it was last asked for (UTC).</summary>
        public DateTime CheckedAt { get; set; }

        /// <summary>Gets or sets when the whole series was last asked for (UTC), for the weekly corrections.</summary>
        public DateTime WholeAt { get; set; }
    }
}
