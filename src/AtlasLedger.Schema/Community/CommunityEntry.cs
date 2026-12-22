// <copyright file="CommunityEntry.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// The portfolio a person has published.  Keyed by the profile, which is what allows one each, across every household.
    /// </summary>
    public sealed class CommunityEntry
    {
        /// <summary>Gets or sets the person's profile.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets the household; never shown to anyone else.</summary>
        public Guid TenantId { get; set; }

        /// <summary>Gets or sets the portfolio; never shown to anyone else.</summary>
        public Guid PortfolioId { get; set; }

        /// <summary>Gets or sets the portfolio's display name when it was published; the leaderboard shows the one it has now.</summary>
        public string PublicName { get; set; } = string.Empty;

        /// <summary>Gets or sets when it was published; its score counts from the first close after this.</summary>
        public DateTimeOffset PublishedAt { get; set; }
    }
}
