// <copyright file="CommunityAvatar.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;

    /// <summary>
    /// A profile's picture.  Each upload is a new row with a new key, so its address can be cached for good.
    /// </summary>
    public sealed class CommunityAvatar
    {
        /// <summary>Gets or sets the picture's public key.</summary>
        public Guid AvatarId { get; set; }

        /// <summary>Gets or sets the profile it belongs to.</summary>
        public Guid ProfileId { get; set; }

        /// <summary>Gets or sets the picture: a 256 by 256 PNG the server wrote itself.</summary>
        public byte[] Png { get; set; } = [];

        /// <summary>Gets or sets when it was uploaded.</summary>
        public DateTimeOffset UploadedAt { get; set; }
    }
}
