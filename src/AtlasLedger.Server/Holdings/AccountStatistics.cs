// <copyright file="AccountStatistics.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// An account's performance over its history, measured from its daily returns as purely as the data allows: no
    /// adjustment for luck or for how short the history is.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="From">The first day valued.</param>
    /// <param name="Through">The last day valued.</param>
    /// <param name="Value">Its value at the last close.</param>
    /// <param name="NetFlows">What came in less what went out, over the history.</param>
    /// <param name="Returns">How many daily returns were measured.</param>
    /// <param name="TotalReturn">The returns compounded: (1 + r₁)(1 + r₂)… − 1 (time-weighted, so deposits don't count as
    /// gains).</param>
    /// <param name="AnnualizedReturn">The total return a year: (1 + total)^(252 ÷ returns) − 1.</param>
    /// <param name="Volatility">The daily returns' standard deviation (sample), × √252.</param>
    /// <param name="SharpeRatio">The daily excess returns' (return − risk-free return) mean ÷ their standard deviation
    /// (sample), × √252; null with fewer than two returns, or none varying.</param>
    /// <param name="MaximumDrawdown">The largest fall from a peak of the compounded returns, as a fraction (0.12 for 12%).</param>
    /// <param name="IsRanked">Whether there are enough returns to rank it (<see cref="AccountHistoryFold.ReturnsToRank"/>).</param>
    /// <param name="Gaps">Why some days have no value or no return.</param>
    public sealed record AccountStatistics(
        Guid AccountId,
        DateOnly? From,
        DateOnly? Through,
        decimal? Value,
        decimal NetFlows,
        int Returns,
        decimal? TotalReturn,
        decimal? AnnualizedReturn,
        decimal? Volatility,
        decimal? SharpeRatio,
        decimal? MaximumDrawdown,
        bool IsRanked,
        IReadOnlyList<string> Gaps);
}
