// <copyright file="PublicProfile.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// The caller's own public profile (<c>v1/me/profile</c>): the picture others see beside
    /// their portfolio on the leaderboard.  Nothing in
    /// it says who they are to the ledger: no tenant, email or sign-in ID.
    /// </summary>
    /// <param name="ProfileId">The profile's public key: random, and never the person's object ID.</param>
    /// <param name="AvatarId">The picture, or null to show initials.</param>
    public sealed record PublicProfile(Guid ProfileId, Guid? AvatarId);
}
