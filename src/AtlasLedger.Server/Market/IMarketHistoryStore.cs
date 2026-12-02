// <copyright file="IMarketHistoryStore.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The market history kept in our own database: the vendor's daily closes, dividends and splits by ticker, and the
    /// risk-free rate, the same for every tenant.  Read at start-up instead of the vendor; written with what is fetched.
    /// </summary>
    public interface IMarketHistoryStore
    {
        /// <summary>What has been fetched of a series; null if nothing has.</summary>
        Task<SeriesCoverage?> GetCoverageAsync(MarketSeriesKind kind, string code, CancellationToken cancellationToken);

        /// <summary>A ticker's closes from one day through another, oldest first.</summary>
        Task<IReadOnlyList<DailyClose>> ReadClosesAsync(string ticker, DateOnly from, DateOnly through, CancellationToken cancellationToken);

        /// <summary>A ticker's dividends with an ex-date from a day on, oldest first.</summary>
        Task<IReadOnlyList<CashDividend>> ReadDividendsAsync(string ticker, DateOnly from, CancellationToken cancellationToken);

        /// <summary>A ticker's splits from a day on, oldest first.</summary>
        Task<IReadOnlyList<StockSplit>> ReadSplitsAsync(string ticker, DateOnly from, CancellationToken cancellationToken);

        /// <summary>A rate from a day on, oldest first.</summary>
        Task<IReadOnlyList<DailyRate>> ReadRatesAsync(string code, DateOnly from, CancellationToken cancellationToken);

        /// <summary>
        /// Stores what was fetched of a series, and its coverage, in one transaction: new rows inserted, changed rows
        /// updated, and, when <paramref name="replace"/> is given (a whole range fetched again), rows in that range the
        /// vendor no longer has deleted.
        /// </summary>
        Task SaveAsync(MarketSeriesKind kind, string code, MarketRows rows, SeriesCoverage coverage, (DateOnly From, DateOnly Through)? replace, CancellationToken cancellationToken);
    }
}
