// <copyright file="CommunityBoard.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>A day's leaderboard.</summary>
    public sealed class CommunityBoard
    {
        /// <summary>Gets or sets the close it was measured at.</summary>
        public DateOnly BoardDate { get; set; }

        /// <summary>Gets or sets a value indicating whether the morning's run has been over it: nothing changes it after that.</summary>
        public bool IsFinal { get; set; }

        /// <summary>Gets or sets when it was last posted.</summary>
        public DateTimeOffset PostedAt { get; set; }
    }
}
