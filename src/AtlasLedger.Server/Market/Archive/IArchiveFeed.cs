// <copyright file="IArchiveFeed.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// What the archive's writer asks of the vendor, in the archive's own records.  The one place that knows the vendor's
    /// addresses, field names and prices in calls; tests answer it with made-up data.
    /// </summary>
    public interface IArchiveFeed
    {
        /// <summary>Gets the exchange the feed reads (EODHD's code, "US").</summary>
        string Exchange { get; }

        /// <summary>A listing's daily bars over a range (1 call).</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="from">The first day.</param>
        /// <param name="through">The last day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The bars.</returns>
        Task<FeedAnswer<ArchivedBar>> GetBarsAsync(string code, DateOnly from, DateOnly through, CancellationToken cancellationToken);

        /// <summary>Every listing's bar for one day (100 calls); only rows dated that day.</summary>
        /// <param name="day">The market day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The bars.</returns>
        Task<FeedAnswer<ArchivedBar>> GetDayBarsAsync(DateOnly day, CancellationToken cancellationToken);

        /// <summary>A listing's dividends from a day (1 call).</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="from">The first ex-dividend day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The dividends.</returns>
        Task<FeedAnswer<ArchivedDividend>> GetDividendsAsync(string code, DateOnly from, CancellationToken cancellationToken);

        /// <summary>Every listing's dividends going ex on one day (100 calls).</summary>
        /// <param name="day">The market day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The dividends.</returns>
        Task<FeedAnswer<ArchivedDividend>> GetDayDividendsAsync(DateOnly day, CancellationToken cancellationToken);

        /// <summary>A listing's splits, all of them (1 call).</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The splits.</returns>
        Task<FeedAnswer<ArchivedSplit>> GetSplitsAsync(string code, CancellationToken cancellationToken);

        /// <summary>Every listing's splits taking effect on one day (100 calls).</summary>
        /// <param name="day">The market day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The splits.</returns>
        Task<FeedAnswer<ArchivedSplit>> GetDaySplitsAsync(DateOnly day, CancellationToken cancellationToken);

        /// <summary>The exchange's symbol list (1 call), active or delisted.</summary>
        /// <param name="delisted">Whether to ask for the delisted list.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The listings.</returns>
        Task<FeedAnswer<ArchivedListing>> GetListingsAsync(bool delisted, CancellationToken cancellationToken);

        /// <summary>A company's whole fundamentals answer, as it came (10 calls).</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The answer's bytes: one row, the body.</returns>
        Task<FeedAnswer<byte[]>> GetFundamentalsAsync(string code, CancellationToken cancellationToken);
    }
}
