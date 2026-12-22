// <copyright file="CommunityProfile.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// A person's public face: the name and picture on the leaderboard.  Its key is random, so it can be shown to anyone; what ties
    /// it to a sign-in is <see cref="CommunityProfileIdentity"/>, which never leaves the server.
    /// </summary>
    public sealed class CommunityProfile
    {
        /// <summary>Gets or sets the profile's public key.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets the name others see.</summary>
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>Gets or sets the picture, or null for initials.</summary>
        public Guid? AvatarId { get; set; }

        /// <summary>Gets or sets when the profile was made.</summary>
        public DateTimeOffset CreatedAt { get; set; }

        /// <summary>Gets or sets when the name was last set; it can change again 30 days later.</summary>
        public DateTimeOffset NameChangedAt { get; set; }
    }
}
