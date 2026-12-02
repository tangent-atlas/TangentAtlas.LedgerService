// <copyright file="JobOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;

    /// <summary>
    /// Settings for jobs.
    /// </summary>
    public sealed class JobOptions
    {
        /// <summary>
        /// The settings section.
        /// </summary>
        public const string SectionName = "Jobs";

        /// <summary>
        /// Gets or sets a value indicating whether jobs marked for market days skip the NYSE's holidays (tests turn it off,
        /// so they run on any day).
        /// </summary>
        public bool MarketHolidays { get; set; } = true;

        /// <summary>
        /// Gets or sets how long a service that ended or failed while it should be on waits before it is started again.
        /// </summary>
        public TimeSpan RestartDelay { get; set; } = TimeSpan.FromSeconds(30);
    }
}
