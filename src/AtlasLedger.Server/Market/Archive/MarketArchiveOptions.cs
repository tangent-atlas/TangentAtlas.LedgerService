// <copyright file="MarketArchiveOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>The settings of the archive's service (the market-archive switch).</summary>
    public sealed class MarketArchiveOptions
    {
        /// <summary>The configuration section.</summary>
        public const string SectionName = "MarketArchive";

        /// <summary>Gets or sets a value indicating whether the server keeps the archive up each market day (needs the vendor's token and the ledger's database).</summary>
        public bool Enabled { get; set; }

        /// <summary>Gets or sets how many days back the gap check looks: a day missing within it is filled by date.</summary>
        public int GapDays { get; set; } = 60;

        /// <summary>Gets or sets the API calls the service may spend in a day (UTC) on keeping up and filling gaps; a day's three bulk files cost 300.</summary>
        public int DailyCallBudget { get; set; } = 2_000;

        /// <summary>Gets or sets how often the last days' bulk files are fetched again, to add what the vendor has corrected.</summary>
        public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromDays(7);

        /// <summary>Gets or sets how many days back a refresh goes.</summary>
        public int RefreshDays { get; set; } = 30;

        /// <summary>Gets or sets the API calls a refresh may spend (about 21 market days at 300 calls each).</summary>
        public int RefreshCallBudget { get; set; } = 7_000;

        /// <summary>Gets or sets how often the service looks for what's missing.</summary>
        public TimeSpan CheckInterval { get; set; } = TimeSpan.FromMinutes(15);
    }
}
