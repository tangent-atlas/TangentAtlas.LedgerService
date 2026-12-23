// <copyright file="LeaderboardOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;

    /// <summary>The leaderboard's own switch (<c>Leaderboard</c>).  Publishing works without it; only the scoring waits.</summary>
    public sealed class LeaderboardOptions
    {
        /// <summary>The configuration section.</summary>
        public const string SectionName = "Leaderboard";

        /// <summary>Gets or sets a value indicating whether published portfolios are scored.</summary>
        public bool Enabled { get; set; }

        /// <summary>Gets or sets how often the service looks at the clock.  It touches the database only when a board is due.</summary>
        public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(1);
    }
}
