// <copyright file="IRankingSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Where the ranking's inputs come from: the vendor (EODHD), or a fake in tests.
    /// </summary>
    public interface IRankingSource
    {
        /// <summary>Every US listing's close and volume on a day: empty when the market didn't trade that day.</summary>
        /// <param name="day">The day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The day's bars.</returns>
        Task<IReadOnlyList<DailyBar>> GetDayAsync(DateOnly day, CancellationToken cancellationToken);

        /// <summary>The vendor's lists of US symbols, listed and delisted, by code.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The symbols.</returns>
        Task<IReadOnlyDictionary<string, VendorSymbol>> GetSymbolsAsync(CancellationToken cancellationToken);

        /// <summary>A listing's company data, share counts and first close, or null when the vendor has none.</summary>
        /// <param name="code">The listing.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The facts.</returns>
        Task<CompanyFacts?> GetCompanyAsync(string code, CancellationToken cancellationToken);

        /// <summary>A listing's raw closes from one day to another (for the audit).</summary>
        /// <param name="code">The listing.</param>
        /// <param name="first">The first day.</param>
        /// <param name="last">The last day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The closes, oldest first.</returns>
        Task<IReadOnlyList<RawClose>> GetClosesAsync(string code, DateOnly first, DateOnly last, CancellationToken cancellationToken);
    }
}
