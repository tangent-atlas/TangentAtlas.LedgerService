// <copyright file="CommunityNameClaim.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// A display name taken.  The key makes names unique, by how they look and not how they are typed; a name given up stays
    /// here, reserved, so nobody can step into it the next day.
    /// </summary>
    public sealed class CommunityNameClaim
    {
        /// <summary>Gets or sets the name as it looks (<c>DisplayNameRules.KeyOf</c>).</summary>
        public string NameKey { get; set; } = string.Empty;

        /// <summary>Gets or sets the profile that holds it, or last did.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets when a name given up is free again; null while it is in use.</summary>
        public DateTimeOffset? ReservedUntil { get; set; }
    }
}
