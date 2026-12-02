// <copyright file="RankedCompany.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    /// <summary>
    /// A company in a ranking: its place, the listing it is held through, and its full market value that day.
    /// </summary>
    /// <param name="Rank">Its place, from 1 (the largest).</param>
    /// <param name="Code">The listing it is held through: its most traded class.</param>
    /// <param name="Cik">The company's SEC CIK (its key across share classes).</param>
    /// <param name="Name">The company's name.</param>
    /// <param name="Exchange">The held listing's exchange.</param>
    /// <param name="Close">The held listing's close that day.</param>
    /// <param name="Shares">The held listing's shares outstanding, as last reported.</param>
    /// <param name="Value">The company's full market value: the largest shares × close among its classes.</param>
    public sealed record RankedCompany(int Rank, string Code, string Cik, string Name, string Exchange, decimal Close, decimal Shares, decimal Value);
}
