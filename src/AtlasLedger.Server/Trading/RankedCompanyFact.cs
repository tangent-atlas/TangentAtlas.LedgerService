// <copyright file="RankedCompanyFact.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// A company of the ranking in force for an index, published to every tenant's rules from the server's rankings (public market data, not tenant data, never persisted). The ranking is only an ordered list; the rules decide what it means for a portfolio.
    /// </summary>
    /// <param name="IndexCode">The index (TA500).</param>
    /// <param name="RankingDay">The ranking's day.</param>
    /// <param name="RebalanceDay">Its rebalance day: from that close its members are held.</param>
    /// <param name="Rank">Its rank, from 1.</param>
    /// <param name="Cik">The company's SEC CIK: what it is.</param>
    /// <param name="Code">The listing it is held through (its most-traded class).</param>
    /// <param name="Name">Its name.</param>
    /// <param name="RebalanceValue">Its full market value at the rebalance's close: the ranking day's value grown by its total return to the rebalance.</param>
    public sealed record RankedCompanyFact(string IndexCode, DateOnly RankingDay, DateOnly RebalanceDay, int Rank, string Cik, string Code, string Name, decimal RebalanceValue);
}
