// <copyright file="Ranking.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One quarter's ranking: the companies by full market value at the ranking day's close.
    /// </summary>
    /// <param name="RankingDay">The ranking day (the second Friday of March, June, September or December).</param>
    /// <param name="TradingDay">The close it was ranked at: the ranking day, or the last trading day before it.</param>
    /// <param name="Companies">The ranked companies, largest first.</param>
    /// <param name="Examined">How many listings were examined (the pool, by value traded that day).</param>
    /// <param name="Unknown">Listings the vendor had no company data for (named so a gap can be looked into).</param>
    public sealed record Ranking(DateOnly RankingDay, DateOnly TradingDay, IReadOnlyList<RankedCompany> Companies, int Examined, IReadOnlyList<string> Unknown);
}
