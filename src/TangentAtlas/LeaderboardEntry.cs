// <copyright file="LeaderboardEntry.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// The caller's own leaderboard entry (<c>v1/me/leaderboard-entry</c>).  It names the tenant and the portfolio, so it is
    /// only ever sent to the person who published it.
    /// </summary>
    /// <param name="TenantId">The household the portfolio is in.</param>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="PublicName">What the leaderboard calls it.</param>
    /// <param name="PublishedAt">When it was published; its score counts from the first close after this.</param>
    public sealed record LeaderboardEntry(Guid TenantId, Guid PortfolioId, string PublicName, DateTimeOffset PublishedAt);
}
