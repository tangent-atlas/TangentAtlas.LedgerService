// <copyright file="SecurityFundamentalsDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// A security's basic fundamentals, as the vendor reports them (founder, December 11: the holding page): figures it
    /// reports, never its estimates or forecasts (no predictions, in any form).  Each is null when the vendor has none.
    /// </summary>
    /// <param name="Ticker">Its ticker.</param>
    /// <param name="Currency">The currency its amounts are in.</param>
    /// <param name="Sector">Its sector.</param>
    /// <param name="Industry">Its industry.</param>
    /// <param name="HeadOffice">Where its head office is ("Cupertino, CA, United States").</param>
    /// <param name="MarketCapitalization">Its market value.</param>
    /// <param name="SharesOutstanding">Its shares outstanding.</param>
    /// <param name="PriceEarningsRatio">Its price over its trailing twelve months' earnings.</param>
    /// <param name="DividendYield">Its dividend yield, a fraction (0.0044 is 0.44%).</param>
    /// <param name="FiftyTwoWeekLow">Its lowest price in the last 52 weeks.</param>
    /// <param name="FiftyTwoWeekHigh">Its highest price in the last 52 weeks.</param>
    /// <param name="NextEarnings">The day its next earnings are to be reported, as announced.</param>
    /// <param name="FetchedAt">When the vendor was asked.</param>
    public sealed record SecurityFundamentalsDto(
        string Ticker,
        string? Currency,
        string? Sector,
        string? Industry,
        string? HeadOffice,
        decimal? MarketCapitalization,
        decimal? SharesOutstanding,
        decimal? PriceEarningsRatio,
        decimal? DividendYield,
        decimal? FiftyTwoWeekLow,
        decimal? FiftyTwoWeekHigh,
        DateOnly? NextEarnings,
        DateTimeOffset FetchedAt);
}
