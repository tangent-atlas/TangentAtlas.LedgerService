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

            // The same portfolio keeps its publish time: a new name, or publishing it again, is not a new start for the score.
            return (current with { PublicName = requested.PublicName }, []);
        }
    }
}
