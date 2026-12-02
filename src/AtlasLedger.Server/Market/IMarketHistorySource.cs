// <copyright file="IMarketHistorySource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Where market history comes from: a vendor's closing prices and corporate actions for US tickers, and a published
    /// interest rate.
    /// </summary>
    public interface IMarketHistorySource
    {
        /// <summary>Gets a ticker's closes from one day through another.</summary>
        /// <param name="ticker">The ticker, as the tenant knows it (BRK.B).</param>
        /// <param name="from">The first day.</param>
        /// <param name="through">The last day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The closes the vendor has, in date order.</returns>
        Task<IReadOnlyList<DailyClose>> GetClosesAsync(string ticker, DateOnly from, DateOnly through, CancellationToken cancellationToken);

        /// <summary>Gets a ticker's cash dividends with an ex-date from a day on (announced ones included).</summary>
        /// <param name="ticker">The ticker.</param>
        /// <param name="from">The first ex-date.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The dividends.</returns>
        Task<IReadOnlyList<CashDividend>> GetDividendsAsync(string ticker, DateOnly from, CancellationToken cancellationToken);

        /// <summary>Gets a ticker's splits from a day on.</summary>
        /// <param name="ticker">The ticker.</param>
        /// <param name="from">The first day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The splits.</returns>
        Task<IReadOnlyList<StockSplit>> GetSplitsAsync(string ticker, DateOnly from, CancellationToken cancellationToken);

        /// <summary>Gets a published rate's values from a day on.</summary>
        /// <param name="code">The rate's code.</param>
        /// <param name="from">The first day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The rates, in date order.</returns>
        Task<IReadOnlyList<DailyRate>> GetRatesAsync(string code, DateOnly from, CancellationToken cancellationToken);
    }
}
