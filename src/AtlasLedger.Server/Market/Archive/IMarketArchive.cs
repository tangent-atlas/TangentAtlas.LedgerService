// <copyright file="IMarketArchive.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The market archive (market-archive-design.md): EODHD's data in EODHD's shape, append-only.  Adding keeps a row only
    /// where it differs from the last one kept for its key (or there was none, or it was removed), stamped with when it was
    /// fetched; nothing is overwritten.  Every read takes an optional time and returns the archive as it stood then: the
    /// last row kept for each key at or before it, leaving out the ones marked removed.  Null reads it as it stands now.
    /// </summary>
    public interface IMarketArchive
    {
        /// <summary>Adds daily bars.</summary>
        /// <param name="bars">The bars, as fetched.</param>
        /// <param name="fetchedAt">When they were fetched.</param>
        /// <param name="whole">What the fetch covered whole (a listing's series over a range), if it did; null for a bulk day.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The rows added: new, changed, or marked removed.</returns>
        Task<int> AddBarsAsync(IReadOnlyList<ArchivedBar> bars, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken);

        /// <summary>Adds dividends.</summary>
        /// <param name="dividends">The dividends, as fetched.</param>
        /// <param name="fetchedAt">When they were fetched.</param>
        /// <param name="whole">What the fetch covered whole, if it did.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The rows added.</returns>
        Task<int> AddDividendsAsync(IReadOnlyList<ArchivedDividend> dividends, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken);

        /// <summary>Adds splits.</summary>
        /// <param name="splits">The splits, as fetched.</param>
        /// <param name="fetchedAt">When they were fetched.</param>
        /// <param name="whole">What the fetch covered whole, if it did.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The rows added.</returns>
        Task<int> AddSplitsAsync(IReadOnlyList<ArchivedSplit> splits, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken);

        /// <summary>Adds listings.</summary>
        /// <param name="listings">The listings, as fetched.</param>
        /// <param name="fetchedAt">When they were fetched.</param>
        /// <param name="whole">The exchange, when these are its whole symbol lists (active and delisted); null otherwise.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The rows added.</returns>
        Task<int> AddListingsAsync(IReadOnlyList<ArchivedListing> listings, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken);

        /// <summary>Adds share counts.</summary>
        /// <param name="counts">The counts, as read from a fundamentals answer.</param>
        /// <param name="fetchedAt">When the answer was fetched.</param>
        /// <param name="whole">The listing, when these are every count the answer gave; null otherwise.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The rows added.</returns>
        Task<int> AddShareCountsAsync(IReadOnlyList<ArchivedShareCount> counts, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken);

        /// <summary>Adds rates.</summary>
        /// <param name="rates">The rates, as fetched.</param>
        /// <param name="fetchedAt">When they were fetched.</param>
        /// <param name="whole">What the fetch covered whole, if it did.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>The rows added.</returns>
        Task<int> AddRatesAsync(IReadOnlyList<ArchivedRate> rates, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken);

        /// <summary>Adds a fundamentals answer, if it differs from the last one kept for the listing and sections.</summary>
        /// <param name="fundamentals">The answer.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>Whether it was added.</returns>
        Task<bool> AddFundamentalsAsync(ArchivedFundamentals fundamentals, CancellationToken cancellationToken);

        /// <summary>Reads a listing's bars.</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="from">The first day.</param>
        /// <param name="through">The last day.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The bars, oldest first.</returns>
        Task<IReadOnlyList<ArchivedBar>> ReadBarsAsync(string code, string exchange, DateOnly from, DateOnly through, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads every listing's bar for a day on an exchange (what a bulk day file gave, and corrections since).</summary>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="day">The market day.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The bars, by code.</returns>
        Task<IReadOnlyList<ArchivedBar>> ReadDayAsync(string exchange, DateOnly day, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads a listing's dividends.</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="from">The first ex-dividend day.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The dividends, oldest first.</returns>
        Task<IReadOnlyList<ArchivedDividend>> ReadDividendsAsync(string code, string exchange, DateOnly from, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads a listing's splits.</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="from">The first day.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The splits, oldest first.</returns>
        Task<IReadOnlyList<ArchivedSplit>> ReadSplitsAsync(string code, string exchange, DateOnly from, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads an exchange's listings.</summary>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The listings, by code.</returns>
        Task<IReadOnlyList<ArchivedListing>> ReadListingsAsync(string exchange, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads a listing's share counts.</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The counts, oldest period first.</returns>
        Task<IReadOnlyList<ArchivedShareCount>> ReadShareCountsAsync(string code, string exchange, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads a rate's days.</summary>
        /// <param name="code">The series.</param>
        /// <param name="from">The first day.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The rates, oldest first.</returns>
        Task<IReadOnlyList<ArchivedRate>> ReadRatesAsync(string code, DateOnly from, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads the last fundamentals answer kept for a listing and sections.</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="exchange">EODHD's exchange.</param>
        /// <param name="sections">The sections asked for.</param>
        /// <param name="asOf">The archive as it stood then; null for now.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The answer, or null if none was kept by then.</returns>
        Task<ArchivedFundamentals?> ReadFundamentalsAsync(string code, string exchange, string sections, DateTimeOffset? asOf, CancellationToken cancellationToken);

        /// <summary>Reads what has been asked of a series.</summary>
        /// <param name="series">The series.</param>
        /// <param name="code">EODHD's code (or the rate's series).</param>
        /// <param name="exchange">EODHD's exchange (empty for a rate).</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The coverage, or null if nothing has been asked.</returns>
        Task<ArchiveCoverage?> GetCoverageAsync(ArchiveSeries series, string code, string exchange, CancellationToken cancellationToken);

        /// <summary>Keeps what has been asked of a series.</summary>
        /// <param name="coverage">The coverage.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>A task.</returns>
        Task SetCoverageAsync(ArchiveCoverage coverage, CancellationToken cancellationToken);

        /// <summary>Records a request to the vendor.</summary>
        /// <param name="fetch">The request.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>A task.</returns>
        Task AddFetchAsync(ArchiveFetch fetch, CancellationToken cancellationToken);

        /// <summary>Reads the market days an endpoint's bulk files were answered for, within a range: the gap check's input.</summary>
        /// <param name="endpoint">The endpoint and its kind ("eod-bulk-last-day", "eod-bulk-last-day?type=splits").</param>
        /// <param name="from">The first day.</param>
        /// <param name="through">The last day.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The days.</returns>
        Task<IReadOnlySet<DateOnly>> ReadAnsweredDaysAsync(string endpoint, DateOnly from, DateOnly through, CancellationToken cancellationToken);

        /// <summary>
        /// When an endpoint's bulk file for a day was last answered: the archive read as of then gives that day's rows as the
        /// file gave them, whatever a listing's history fetched later says of the same day (the vendor restates past volume for
        /// later splits).
        /// </summary>
        /// <param name="endpoint">The endpoint and its kind ("eod-bulk-last-day").</param>
        /// <param name="day">The market day.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The time, or null if none was answered.</returns>
        Task<DateTimeOffset?> ReadAnsweredAtAsync(string endpoint, DateOnly day, CancellationToken cancellationToken);
    }
}
