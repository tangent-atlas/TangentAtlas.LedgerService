// <copyright file="AccountPerformance.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// An account's performance, measured from its daily returns.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="From">The first day valued.</param>
    /// <param name="Through">The last day valued.</param>
    /// <param name="Value">Its value at the last close.</param>
    /// <param name="NetFlows">What came in less what went out.</param>
    /// <param name="Returns">How many daily returns were measured.</param>
    /// <param name="TotalReturn">The returns compounded (time-weighted).</param>
    /// <param name="AnnualizedReturn">The total return a year.</param>
    /// <param name="Volatility">The daily returns' standard deviation, annualized.</param>
    /// <param name="SharpeRatio">The daily excess returns' mean ÷ their standard deviation, annualized.</param>
    /// <param name="MaximumDrawdown">The largest fall from a peak, as a fraction.</param>
    /// <param name="IsRanked">Whether there are enough returns to rank it.</param>
    /// <param name="Gaps">Why some days have no value or no return.</param>
    public sealed record AccountPerformance(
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
