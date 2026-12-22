// <copyright file="CommunityRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>
    /// The decisions both stores make, apart from how they keep what was decided, so the one in memory can't drift from the one
    /// in SQL Server.
    /// </summary>
    public static class CommunityRules
    {
        /// <summary>How long a person waits between changes of name.</summary>
        public static readonly TimeSpan NameChangeWait = TimeSpan.FromDays(30);

        /// <summary>How long a name given up stays reserved, so nobody can pose as the person who had it.</summary>
        public static readonly TimeSpan NameReservation = TimeSpan.FromDays(90);

        /// <summary>Whether a person may have a display name.</summary>
        /// <param name="profile">Their profile; null if they have none yet.</param>
        /// <param name="claim">The claim on the name; null if nobody has had it.</param>
        /// <param name="now">The time.</param>
        /// <returns>The decision.</returns>
        public static DisplayNameOutcome DecideName(StoredProfile? profile, NameClaim? claim, DateTimeOffset now)
        {
            if (profile != null && now < profile.NameChangedAt + NameChangeWait)
            {
                return DisplayNameOutcome.TooSoon;
            }

            var isHeld = claim != null && (claim.ReservedUntil is not { } until || now < until);
            return isHeld && claim!.ProfileId != profile?.ProfileId ? DisplayNameOutcome.Taken : DisplayNameOutcome.Set;
        }

        /// <summary>The entry a person has after publishing, and what to record of it.</summary>
        /// <param name="current">Their entry now, if any.</param>
        /// <param name="requested">The entry asked for, published now.</param>
        /// <param name="wording">The version of the wording they agreed to.</param>
        /// <returns>The entry to keep, and the lines for the consent log (none if nothing changed).</returns>
        public static (LeaderboardEntry Entry, IReadOnlyList<ConsentRecord> Consent) Publish(LeaderboardEntry? current, LeaderboardEntry requested, string wording)
        {
            ArgumentNullException.ThrowIfNull(requested);
            var now = requested.PublishedAt;
            if (current == null)
            {
                return (requested, [new ConsentRecord(ConsentAction.Published, requested, now, wording)]);
            }

            if ((current.TenantId, current.PortfolioId) != (requested.TenantId, requested.PortfolioId))
            {
                return (requested, [new ConsentRecord(ConsentAction.Removed, current, now, null), new ConsentRecord(ConsentAction.Published, requested, now, wording)]);
            }

            // The same portfolio keeps its publish time: a new name is not a new start for the score.
            var renamed = current with { PublicName = requested.PublicName };
            return (renamed, renamed == current ? [] : [new ConsentRecord(ConsentAction.Renamed, renamed, now, wording)]);
        }
    }
}
