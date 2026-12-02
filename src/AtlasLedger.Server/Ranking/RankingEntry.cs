// <copyright file="RankingEntry.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    /// <summary>A company's place in a stored ranking.</summary>
    /// <param name="Rank">Its place, from 1.</param>
    /// <param name="Code">The listing it is held through, as the vendor names it.</param>
    /// <param name="Cik">The company's SEC CIK.</param>
    /// <param name="Name">The company's name.</param>
    /// <param name="Exchange">The listing's exchange.</param>
    /// <param name="MarketValue">The company's full market value that day.</param>
    public sealed record RankingEntry(int Rank, string Code, string Cik, string Name, string Exchange, decimal MarketValue);
}
