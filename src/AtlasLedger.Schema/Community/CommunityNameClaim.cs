// <copyright file="CommunityNameClaim.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>A display name in use.  The key makes names unique by how they look, and not how they are typed.</summary>
    public sealed class CommunityNameClaim
    {
        /// <summary>Gets or sets the name as it looks (<c>DisplayNameRules.KeyOf</c>).</summary>
        public string NameKey { get; set; } = string.Empty;

        /// <summary>Gets or sets the profile that has it.</summary>
        public Guid ProfileId { get; set; }
    }
}
