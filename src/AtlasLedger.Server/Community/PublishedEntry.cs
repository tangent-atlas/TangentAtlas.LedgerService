// <copyright file="PublishedEntry.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>A published portfolio, and who published it.</summary>
    /// <param name="ProfileId">Their profile.</param>
    /// <param name="Entry">The portfolio.</param>
    /// <param name="People">The sign-ins the profile belongs to.</param>
    public sealed record PublishedEntry(Guid ProfileId, LeaderboardEntry Entry, IReadOnlyList<PersonIdentity> People);
}
