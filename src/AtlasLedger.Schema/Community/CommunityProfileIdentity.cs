// <copyright file="CommunityProfileIdentity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// Which profile a sign-in owns.  One person has one profile, whatever households they belong to, so it is keyed by the
    /// identity and not by any tenant's user.
    /// </summary>
    public sealed class CommunityProfileIdentity
    {
        /// <summary>Gets or sets the identity provider.</summary>
        public string Issuer { get; set; } = string.Empty;

        /// <summary>Gets or sets the person's object ID there.</summary>
        public string Subject { get; set; } = string.Empty;

        /// <summary>Gets or sets their profile.</summary>
        public Guid ProfileId { get; set; }
    }
}
