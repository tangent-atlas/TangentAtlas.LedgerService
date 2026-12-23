// <copyright file="Leaderboard.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>The leaderboard (<c>v1/leaderboard</c>), a page at a time.</summary>
    /// <param name="Date">The close it was measured at; null before the first.</param>
    /// <param name="Count">How many entries there are on all its pages.</param>
    /// <param name="Rows">This page's entries, best first; those with no score yet come last.</param>
    /// <param name="Yours">The caller's own entry, whichever page it is on; null if they have none.</param>
    public sealed record Leaderboard(DateOnly? Date, int Count, IReadOnlyList<LeaderboardRow> Rows, LeaderboardRow? Yours);
}
