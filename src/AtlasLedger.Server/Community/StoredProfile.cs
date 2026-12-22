// <copyright file="StoredProfile.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;

    /// <summary>A public profile as it is stored.</summary>
    /// <param name="ProfileId">The profile's public key.</param>
    /// <param name="DisplayName">The name others see.</param>
    /// <param name="AvatarId">The picture, or null.</param>
    /// <param name="NameChangedAt">When the name was last set.</param>
    public sealed record StoredProfile(Guid ProfileId, string DisplayName, Guid? AvatarId, DateTimeOffset NameChangedAt);
}
