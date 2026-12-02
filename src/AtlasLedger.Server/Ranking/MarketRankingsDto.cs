// <copyright file="MarketRankingsDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System.Collections.Generic;

    /// <summary>An index's rankings, oldest first: what a personal index holds, and held, on each ranking day.</summary>
    /// <param name="IndexCode">The index ("TA500").</param>
    /// <param name="Rankings">Its rankings.</param>
    public sealed record MarketRankingsDto(string IndexCode, IReadOnlyList<MarketRankingDto> Rankings);
}
