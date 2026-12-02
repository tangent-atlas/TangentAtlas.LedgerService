// <copyright file="MarketSeries.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>
    /// What has been fetched of one series (a ticker's closes, dividends or splits, or a rate): every day from From through
    /// Through has been asked of the vendor, and what it had is stored.  FetchedAt is the last fetch; VerifiedAt the last
    /// time the whole series was fetched again to catch the vendor's corrections.
    /// </summary>
    public sealed class MarketSeries
    {
        /// <summary>Gets or sets the kind of series: 0 closes, 1 dividends, 2 splits, 3 rates (a number, as every enum is stored).</summary>
        public int Kind { get; set; }

        /// <summary>Gets or sets the ticker or rate code.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets the first day asked for.</summary>
        public DateOnly From { get; set; }

        /// <summary>Gets or sets the last day the vendor had (closes), or the day it was last asked (the rest).</summary>
        public DateOnly Through { get; set; }

        /// <summary>Gets or sets when it was last fetched.</summary>
        public DateTimeOffset FetchedAt { get; set; }

        /// <summary>Gets or sets when the whole series was last fetched again.</summary>
        public DateTimeOffset VerifiedAt { get; set; }
    }
}
