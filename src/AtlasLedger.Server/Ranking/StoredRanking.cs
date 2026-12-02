// <copyright file="StoredRanking.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;

    /// <summary>A ranking as kept: its day, the closes it was ranked at, and its companies in order.</summary>
    /// <param name="RankingDay">The ranking day.</param>
    /// <param name="TradingDay">The day whose closes it used.</param>
    /// <param name="Companies">Its companies, from the largest.</param>
    public sealed record StoredRanking(DateOnly RankingDay, DateOnly TradingDay, IReadOnlyList<RankingEntry> Companies);
}
