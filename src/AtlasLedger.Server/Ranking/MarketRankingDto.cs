// <copyright file="MarketRankingDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;

    /// <summary>One ranking: its day, the day whose closes it used, and its companies from the largest.</summary>
    /// <param name="RankingDay">The ranking day.</param>
    /// <param name="TradingDay">The day whose closes it used.</param>
    /// <param name="Companies">Its companies.</param>
    public sealed record MarketRankingDto(DateOnly RankingDay, DateOnly TradingDay, IReadOnlyList<MarketRankedCompanyDto> Companies);
}
