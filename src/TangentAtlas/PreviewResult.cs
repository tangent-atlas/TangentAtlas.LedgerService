// <copyright file="PreviewResult.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>What a portfolio's settings would have done over a period, day by day, and its figures.</summary>
    /// <param name="From">The first market day with a return.</param>
    /// <param name="Through">The last.</param>
    /// <param name="StartingValue">Its value at the close before From.</param>
    /// <param name="EndingValue">Its value at the close of Through.</param>
    /// <param name="Figures">Its performance.</param>
    /// <param name="AverageInvested">The average share invested (one when fully invested).</param>
    /// <param name="Values">Its value at each close, from the close before From.</param>
    /// <param name="Problem">Why it couldn't be worked out, when it couldn't.</param>
    /// <param name="LastInvested">The share in stocks at the last close, as the thermostat settled it: what the settings hold
    /// now (founder, December 11: a target is a share of the whole portfolio, so a stock's is its weight times this).</param>
    public sealed record PreviewResult(
        DateOnly? From,
        DateOnly? Through,
        decimal StartingValue,
        decimal? EndingValue,
        PerformanceFigures Figures,
        decimal? AverageInvested,
        IReadOnlyList<(DateOnly Date, decimal Value)> Values,
        string? Problem,
        decimal? LastInvested = null);
}
