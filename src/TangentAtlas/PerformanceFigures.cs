// <copyright file="PerformanceFigures.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Performance measured from daily returns, as purely as the data allows: one formula for the ledger's accounts and
    /// portfolios and the website's five-year preview, so they always agree.
    /// </summary>
    /// <param name="Returns">How many daily returns were measured.</param>
    /// <param name="TotalReturn">The returns compounded: (1 + r₁)(1 + r₂)… − 1.</param>
    /// <param name="AnnualizedReturn">(1 + total)^(252 ÷ returns) − 1.</param>
    /// <param name="Volatility">The daily returns' sample standard deviation × √252.</param>
    /// <param name="SharpeRatio">The daily excess returns' mean ÷ their standard deviation × √252.</param>
    /// <param name="MaximumDrawdown">The worst fall from a peak, as a fraction of the peak.</param>
    public sealed record PerformanceFigures(int Returns, decimal? TotalReturn, decimal? AnnualizedReturn, decimal? Volatility, decimal? SharpeRatio, decimal? MaximumDrawdown);
}
