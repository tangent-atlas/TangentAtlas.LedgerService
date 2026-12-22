// <copyright file="CommunityStanding.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// An entry's figures on a day's leaderboard.  Its rank isn't kept: it is counted when the board is read, so an entry taken
    /// down leaves no gap.
    /// </summary>
    public sealed class CommunityStanding
    {
        /// <summary>Gets or sets the board.</summary>
        public DateOnly BoardDate { get; set; }

        /// <summary>Gets or sets the person's profile.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets the score; null if it can't be measured, as are the other figures.</summary>
        public decimal? SharpeRatio { get; set; }

        /// <summary>Gets or sets the return.</summary>
        public decimal? TotalReturn { get; set; }

        /// <summary>Gets or sets the volatility.</summary>
        public decimal? Volatility { get; set; }

        /// <summary>Gets or sets the worst fall from a peak.</summary>
        public decimal? MaximumDrawdown { get; set; }

        /// <summary>Gets or sets how many daily returns were measured.</summary>
        public int Days { get; set; }
    }
}
