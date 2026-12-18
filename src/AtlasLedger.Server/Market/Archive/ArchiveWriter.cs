// <copyright file="ArchiveWriter.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The one writer of the market archive (market-archive-design.md §5): fetches from the vendor only what the archive
    /// lacks and adds it, never more than its call budget allows, so a run that stops resumes where it stopped.
    /// <list type="bullet">
    /// <item>Listings: the symbol lists, active and delisted (2 calls).</item>
    /// <item>Days: each market day's bulk files for closes, dividends and splits (300 calls), for every day with none
    /// kept: keeping up, and filling a gap, are the same thing.  Refreshing fetches again days already kept, adding only
    /// what differs (a correction).</item>
    /// <item>History: each listing's whole series, one call each for bars, dividends and splits.</item>
    /// <item>Fundamentals: each company's whole answer (10 calls), kept as it came, with the share counts read from it.</item>
    /// </list>
    /// A request that fails is recorded and asked again by the next run; many failures in a row stop the run.
    /// </summary>
    public sealed class ArchiveWriter
    {
        /// <summary>The bulk file's endpoint for closes.</summary>
        public const string BarsEndpoint = "eod-bulk-last-day";

        /// <summary>The bulk file's endpoint for dividends.</summary>
        public const string DividendsEndpoint = "eod-bulk-last-day?type=dividends";

        /// <summary>The bulk file's endpoint for splits.</summary>
        public const string SplitsEndpoint = "eod-bulk-last-day?type=splits";

        /// <summary>The sections a fundamentals answer holds: all of them.</summary>
        public const string AllSections = "all";

        private const int FailuresInARow = 10;

        private const int DayCalls = 300;

        private readonly IMarketArchive archive;

        private readonly IArchiveFeed feed;

        private readonly TimeProvider clock;

        private readonly Dictionary<string, (int Requests, int Calls)> usage = new(StringComparer.Ordinal);

        private int failures;

        /// <summary>
        /// Initializes a new instance of the <see cref="ArchiveWriter"/> class.
        /// </summary>
        /// <param name="archive">The archive.</param>
        /// <param name="feed">The vendor.</param>
        /// <param name="budget">The calls this run may spend.</param>
        /// <param name="clock">The clock.</param>
        public ArchiveWriter(IMarketArchive archive, IArchiveFeed feed, CallBudget budget, TimeProvider? clock = null)
        {
            this.archive = archive ?? throw new ArgumentNullException(nameof(archive));
            this.feed = feed ?? throw new ArgumentNullException(nameof(feed));
            this.Budget = budget ?? throw new ArgumentNullException(nameof(budget));
            this.clock = clock ?? TimeProvider.System;
        }

        /// <summary>Gets the call budget.</summary>
        public CallBudget Budget { get; }

        /// <summary>
        /// The requests made so far and the API calls they cost, by endpoint, the costliest first.
        /// </summary>
        /// <returns>One row for each endpoint.</returns>
        public IReadOnlyList<(string Endpoint, int Requests, int Calls)> Usage() =>
            [.. this.usage.Select(pair => (pair.Key, pair.Value.Requests, pair.Value.Calls)).OrderByDescending(row => row.Calls)];

        /// <summary>The market days in a range with no bulk file kept for one of the three endpoints.</summary>
        /// <param name="from">The first day.</param>
        /// <param name="through">The last day.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The days, oldest first.</returns>
        public async Task<IReadOnlyList<DateOnly>> MissingDaysAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken)
        {
            var bars = await this.archive.ReadAnsweredDaysAsync(BarsEndpoint, from, through, cancellationToken).ConfigureAwait(false);
            var dividends = await this.archive.ReadAnsweredDaysAsync(DividendsEndpoint, from, through, cancellationToken).ConfigureAwait(false);
            var splits = await this.archive.ReadAnsweredDaysAsync(SplitsEndpoint, from, through, cancellationToken).ConfigureAwait(false);
            return [.. MarketDays(from, through).Where(day => !bars.Contains(day) || !dividends.Contains(day) || !splits.Contains(day))];
        }

        /// <summary>The listings (of the types wanted) whose history from a day has not been kept whole.</summary>
        /// <param name="from">The first day of history.</param>
        /// <param name="types">The vendor's types wanted ("Common Stock"); null for all.</param>
        /// <param name="venues">The vendor's venues wanted ("NASDAQ"); null for all.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The listings, active ones first.</returns>
        public async Task<IReadOnlyList<ArchivedListing>> UncoveredListingsAsync(DateOnly from, IReadOnlySet<string>? types, IReadOnlySet<string>? venues, CancellationToken cancellationToken)
        {
            var listings = await this.archive.ReadListingsAsync(this.feed.Exchange, null, cancellationToken).ConfigureAwait(false);
            var uncovered = new List<ArchivedListing>();
            foreach (var listing in listings.Where(listing => (types is null || types.Contains(listing.Type)) && (venues is null || venues.Contains(listing.Venue))).OrderBy(listing => listing.IsDelisted).ThenBy(listing => listing.Code, StringComparer.Ordinal))
            {
                if (await this.UncoveredSeriesAsync(listing.Code, from, cancellationToken).ConfigureAwait(false) is not [])
                {
                    uncovered.Add(listing);
                }
            }

            return uncovered;
        }

        /// <summary>Fetches the symbol lists, active and delisted (2 calls), and adds them.</summary>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>The listings added or changed.</returns>
        public async Task<int> FillListingsAsync(CancellationToken cancellationToken)
        {
            if (!this.Budget.Allows(2))
            {
                return 0;
            }

            var active = await this.RequestAsync("exchange-symbol-list", () => this.feed.GetListingsAsync(false, cancellationToken)).ConfigureAwait(false);
            var delisted = await this.RequestAsync("exchange-symbol-list", () => this.feed.GetListingsAsync(true, cancellationToken)).ConfigureAwait(false);
            if (active is null || delisted is null || !active.Found || !delisted.Found)
            {
                return 0;
            }

            // A company on both lists is its delisted self (it was relisted under the code and delisted again, or the lists overlap).
            var codes = new HashSet<string>(delisted.Rows.Select(listing => listing.Code), StringComparer.Ordinal);
            var rows = delisted.Rows.Concat(active.Rows.Where(listing => !codes.Contains(listing.Code))).ToArray();
            var added = await this.archive.AddListingsAsync(rows, this.clock.GetUtcNow(), new ArchiveScope(this.feed.Exchange, null), cancellationToken).ConfigureAwait(false);
            await this.RecordAsync("exchange-symbol-list", active, null, active.Rows.Count, 0, cancellationToken).ConfigureAwait(false);
            await this.RecordAsync("exchange-symbol-list", delisted, null, delisted.Rows.Count, added, cancellationToken).ConfigureAwait(false);
            return added;
        }

        /// <summary>
        /// Fetches the three bulk files of each market day in a range that has none kept (or of every day, when refreshing),
        /// oldest first.  Stops when the budget can't pay for the next day's.
        /// </summary>
        /// <param name="from">The first day.</param>
        /// <param name="through">The last day: not later than the latest day whose closes are published.</param>
        /// <param name="refresh">Whether to fetch the days again though kept, adding what differs.</param>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>The days finished and the days left.</returns>
        public async Task<FillProgress> FillDaysAsync(DateOnly from, DateOnly through, bool refresh, CancellationToken cancellationToken)
        {
            var days = refresh ? [.. MarketDays(from, through)] : await this.MissingDaysAsync(from, through, cancellationToken).ConfigureAwait(false);
            var bars = refresh ? new HashSet<DateOnly>() : await this.archive.ReadAnsweredDaysAsync(BarsEndpoint, from, through, cancellationToken).ConfigureAwait(false);
            var dividends = refresh ? new HashSet<DateOnly>() : await this.archive.ReadAnsweredDaysAsync(DividendsEndpoint, from, through, cancellationToken).ConfigureAwait(false);
            var splits = refresh ? new HashSet<DateOnly>() : await this.archive.ReadAnsweredDaysAsync(SplitsEndpoint, from, through, cancellationToken).ConfigureAwait(false);
            var done = 0;
            foreach (var day in days)
            {
                var needed = (bars.Contains(day) ? 0 : DayCalls / 3) + (dividends.Contains(day) ? 0 : DayCalls / 3) + (splits.Contains(day) ? 0 : DayCalls / 3);
                if (!this.Budget.Allows(needed))
                {
                    break;
                }

                if (!bars.Contains(day) && await this.RequestAsync(BarsEndpoint, () => this.feed.GetDayBarsAsync(day, cancellationToken)).ConfigureAwait(false) is { } barRows)
                {
                    var added = await this.archive.AddBarsAsync(barRows.Rows, this.clock.GetUtcNow(), null, cancellationToken).ConfigureAwait(false);
                    await this.RecordAsync(BarsEndpoint, barRows, day, barRows.Rows.Count, added, cancellationToken).ConfigureAwait(false);
                }

                if (!dividends.Contains(day) && await this.RequestAsync(DividendsEndpoint, () => this.feed.GetDayDividendsAsync(day, cancellationToken)).ConfigureAwait(false) is { } dividendRows)
                {
                    var added = await this.archive.AddDividendsAsync(dividendRows.Rows, this.clock.GetUtcNow(), null, cancellationToken).ConfigureAwait(false);
                    await this.RecordAsync(DividendsEndpoint, dividendRows, day, dividendRows.Rows.Count, added, cancellationToken).ConfigureAwait(false);
                }

                if (!splits.Contains(day) && await this.RequestAsync(SplitsEndpoint, () => this.feed.GetDaySplitsAsync(day, cancellationToken)).ConfigureAwait(false) is { } splitRows)
                {
                    var added = await this.archive.AddSplitsAsync(splitRows.Rows, this.clock.GetUtcNow(), null, cancellationToken).ConfigureAwait(false);
                    await this.RecordAsync(SplitsEndpoint, splitRows, day, splitRows.Rows.Count, added, cancellationToken).ConfigureAwait(false);
                }

                done++;
            }

            return new FillProgress(done, days.Count - done);
        }

        /// <summary>
        /// Fetches each listing's whole history from a day: bars, dividends and splits, one call each, for every listing
        /// whose series isn't covered from then.  Stops when the budget is spent.
        /// </summary>
        /// <param name="from">The first day of history.</param>
        /// <param name="through">The last day: the latest published close.</param>
        /// <param name="types">The vendor's types wanted; null for all.</param>
        /// <param name="venues">The vendor's venues wanted; null for all.</param>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>The listings finished and the listings left.</returns>
        public async Task<FillProgress> BackfillAsync(DateOnly from, DateOnly through, IReadOnlySet<string>? types, IReadOnlySet<string>? venues, CancellationToken cancellationToken)
        {
            var listings = await this.UncoveredListingsAsync(from, types, venues, cancellationToken).ConfigureAwait(false);
            var done = 0;
            foreach (var listing in listings)
            {
                var series = await this.UncoveredSeriesAsync(listing.Code, from, cancellationToken).ConfigureAwait(false);
                if (!this.Budget.Allows(series.Count))
                {
                    break;
                }

                var now = this.clock.GetUtcNow();
                foreach (var kind in series)
                {
                    await this.FetchSeriesAsync(listing.Code, kind, from, through, now, cancellationToken).ConfigureAwait(false);
                }

                done++;
            }

            return new FillProgress(done, listings.Count - done);
        }

        /// <summary>
        /// Fetches the whole fundamentals answer of each company (10 calls), keeps it as it came, and adds the share counts
        /// read from it.  Stops when the budget is spent.
        /// </summary>
        /// <param name="codes">The companies, most wanted first.</param>
        /// <param name="refresh">Whether to fetch again those already kept (adding the answer only if it differs).</param>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>The companies finished and the companies left.</returns>
        public async Task<FillProgress> FillFundamentalsAsync(IReadOnlyList<string> codes, bool refresh, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(codes);
            var wanted = new List<string>();
            foreach (var code in codes.Distinct(StringComparer.Ordinal))
            {
                if (refresh || !await this.HasAskedFundamentalsAsync(code, cancellationToken).ConfigureAwait(false))
                {
                    wanted.Add(code);
                }
            }

            var done = 0;
            foreach (var code in wanted)
            {
                if (!this.Budget.Allows(10))
                {
                    break;
                }

                await this.FetchFundamentalsAsync(code, cancellationToken).ConfigureAwait(false);
                done++;
            }

            return new FillProgress(done, wanted.Count - done);
        }

        /// <summary>
        /// Fetches one day's bulk file of closes (100 calls) when none is kept for it: the whole market's closes that day,
        /// companies since delisted among them, as a ranking reads them.
        /// </summary>
        /// <param name="day">The market day.</param>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>True when the day's closes are kept (already, or now); false when the budget can't pay for them or the
        /// request failed.</returns>
        public async Task<bool> FillDayBarsAsync(DateOnly day, CancellationToken cancellationToken)
        {
            if ((await this.archive.ReadAnsweredDaysAsync(BarsEndpoint, day, day, cancellationToken).ConfigureAwait(false)).Contains(day))
            {
                return true;
            }

            if (!this.Budget.Allows(DayCalls / 3)
                || await this.RequestAsync(BarsEndpoint, () => this.feed.GetDayBarsAsync(day, cancellationToken)).ConfigureAwait(false) is not { } rows)
            {
                return false;
            }

            var added = await this.archive.AddBarsAsync(rows.Rows, this.clock.GetUtcNow(), null, cancellationToken).ConfigureAwait(false);
            await this.RecordAsync(BarsEndpoint, rows, day, rows.Rows.Count, added, cancellationToken).ConfigureAwait(false);
            return true;
        }

        /// <summary>
        /// What a ranking needs of a company that the archive lacks: its whole fundamentals answer (10 calls), its daily bars
        /// from a day (1 call) and its splits (1 call).  A series kept from that day through the day needed is not asked again.
        /// </summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="from">The first day of bars needed.</param>
        /// <param name="needed">The last day of bars needed.</param>
        /// <param name="through">The last day to ask for when asking: the latest published close.</param>
        /// <param name="cancellationToken">Cancels the run.</param>
        /// <returns>True when the archive holds all of it; false when the budget can't pay for what is missing.</returns>
        public async Task<bool> FillCompanyAsync(string code, DateOnly from, DateOnly needed, DateOnly through, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrEmpty(code);
            var missing = await this.MissingForRankingAsync(code, from, needed, cancellationToken).ConfigureAwait(false);
            var calls = missing.Sum(series => series == ArchiveSeries.Fundamentals ? 10 : 1);
            if (calls == 0)
            {
                return true;
            }

            if (!this.Budget.Allows(calls))
            {
                return false;
            }

            var now = this.clock.GetUtcNow();
            foreach (var series in missing)
            {
                if (series == ArchiveSeries.Fundamentals)
                {
                    await this.FetchFundamentalsAsync(code, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await this.FetchSeriesAsync(code, series, from, through, now, cancellationToken).ConfigureAwait(false);
                }
            }

            return (await this.MissingForRankingAsync(code, from, needed, cancellationToken).ConfigureAwait(false)).Count == 0;
        }

        /// <summary>What a ranking needs of a company that the archive lacks (<see cref="FillCompanyAsync"/>).</summary>
        /// <param name="code">EODHD's code.</param>
        /// <param name="from">The first day of bars needed.</param>
        /// <param name="needed">The last day of bars needed.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>The series missing.</returns>
        public async Task<IReadOnlyList<ArchiveSeries>> MissingForRankingAsync(string code, DateOnly from, DateOnly needed, CancellationToken cancellationToken)
        {
            var missing = new List<ArchiveSeries>();
            if (!await this.HasAskedFundamentalsAsync(code, cancellationToken).ConfigureAwait(false))
            {
                missing.Add(ArchiveSeries.Fundamentals);
            }

            foreach (var series in new[] { ArchiveSeries.DailyBars, ArchiveSeries.Splits })
            {
                var coverage = await this.archive.GetCoverageAsync(series, code, this.feed.Exchange, cancellationToken).ConfigureAwait(false);
                if (coverage is null || coverage.From > from || coverage.Through < needed)
                {
                    missing.Add(series);
                }
            }

            return missing;
        }

        private static IEnumerable<DateOnly> MarketDays(DateOnly from, DateOnly through)
        {
            for (var day = from; day <= through; day = day.AddDays(1))
            {
                if (AtlasLedger.Model.MarketCalendar.IsMarketDay(day))
                {
                    yield return day;
                }
            }
        }

        private async Task<IReadOnlyList<ArchiveSeries>> UncoveredSeriesAsync(string code, DateOnly from, CancellationToken cancellationToken)
        {
            var uncovered = new List<ArchiveSeries>();
            foreach (var series in new[] { ArchiveSeries.DailyBars, ArchiveSeries.Dividends, ArchiveSeries.Splits })
            {
                var coverage = await this.archive.GetCoverageAsync(series, code, this.feed.Exchange, cancellationToken).ConfigureAwait(false);
                if (coverage is null || coverage.From > from)
                {
                    uncovered.Add(series);
                }
            }

            return uncovered;
        }

        private Task CoverAsync(ArchiveSeries series, string code, DateOnly from, DateOnly through, DateTimeOffset now, CancellationToken cancellationToken) =>
            this.archive.SetCoverageAsync(new ArchiveCoverage(series, code, this.feed.Exchange, from, through, now, now), cancellationToken);

        /// <summary>
        /// Whether the vendor has been asked for a company's fundamentals: noted since the ranking reads the archive, or an
        /// answer kept from before.
        /// </summary>
        private async Task<bool> HasAskedFundamentalsAsync(string code, CancellationToken cancellationToken) =>
            await this.archive.GetCoverageAsync(ArchiveSeries.Fundamentals, code, this.feed.Exchange, cancellationToken).ConfigureAwait(false) is not null
            || await this.archive.ReadFundamentalsAsync(code, this.feed.Exchange, AllSections, null, cancellationToken).ConfigureAwait(false) is not null;

        /// <summary>Fetches a company's whole fundamentals answer, keeps it with the share counts read from it, and notes it asked.</summary>
        private async Task FetchFundamentalsAsync(string code, CancellationToken cancellationToken)
        {
            var answer = await this.RequestAsync("fundamentals", () => this.feed.GetFundamentalsAsync(code, cancellationToken)).ConfigureAwait(false);
            if (answer is null)
            {
                return;   // failed: recorded, and asked again next time
            }

            var now = this.clock.GetUtcNow();
            var added = 0;
            if (answer.Found && answer.Rows.Count == 1)
            {
                added += await this.archive.AddFundamentalsAsync(new ArchivedFundamentals(code, this.feed.Exchange, AllSections, now, answer.Rows[0]), cancellationToken).ConfigureAwait(false) ? 1 : 0;
                var counts = EodhdArchiveFeed.ReadShareCounts(code, this.feed.Exchange, answer.Rows[0]);
                added += await this.archive.AddShareCountsAsync(counts, now, new ArchiveScope(this.feed.Exchange, code), cancellationToken).ConfigureAwait(false);
            }

            await this.RecordAsync("fundamentals", answer, null, answer.Rows.Count, added, cancellationToken).ConfigureAwait(false);
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            await this.archive.SetCoverageAsync(new ArchiveCoverage(ArchiveSeries.Fundamentals, code, this.feed.Exchange, today, today, now, now), cancellationToken).ConfigureAwait(false);
        }

        /// <summary>Fetches one of a listing's series whole (1 call) and keeps it, with what was asked.</summary>
        private async Task FetchSeriesAsync(string code, ArchiveSeries kind, DateOnly from, DateOnly through, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var exchange = this.feed.Exchange;
            switch (kind)
            {
                case ArchiveSeries.DailyBars:
                    if (await this.RequestAsync("eod", () => this.feed.GetBarsAsync(code, from, through, cancellationToken)).ConfigureAwait(false) is { } bars)
                    {
                        var added = await this.archive.AddBarsAsync(bars.Rows, now, new ArchiveScope(exchange, code, from, through), cancellationToken).ConfigureAwait(false);
                        await this.RecordAsync("eod", bars, null, bars.Rows.Count, added, cancellationToken).ConfigureAwait(false);
                        await this.CoverAsync(kind, code, from, through, now, cancellationToken).ConfigureAwait(false);
                    }

                    break;
                case ArchiveSeries.Dividends:
                    if (await this.RequestAsync("div", () => this.feed.GetDividendsAsync(code, from, cancellationToken)).ConfigureAwait(false) is { } dividends)
                    {
                        var added = await this.archive.AddDividendsAsync(dividends.Rows, now, new ArchiveScope(exchange, code, from, null), cancellationToken).ConfigureAwait(false);
                        await this.RecordAsync("div", dividends, null, dividends.Rows.Count, added, cancellationToken).ConfigureAwait(false);
                        await this.CoverAsync(kind, code, from, through, now, cancellationToken).ConfigureAwait(false);
                    }

                    break;
                default:
                    if (await this.RequestAsync("splits", () => this.feed.GetSplitsAsync(code, cancellationToken)).ConfigureAwait(false) is { } splits)
                    {
                        var added = await this.archive.AddSplitsAsync(splits.Rows, now, new ArchiveScope(exchange, code), cancellationToken).ConfigureAwait(false);
                        await this.RecordAsync("splits", splits, null, splits.Rows.Count, added, cancellationToken).ConfigureAwait(false);
                        await this.CoverAsync(kind, code, from, through, now, cancellationToken).ConfigureAwait(false);
                    }

                    break;
            }
        }

        /// <summary>Asks the vendor, counting the calls spent; a failed request is recorded and null comes back.</summary>
        private async Task<FeedAnswer<T>?> RequestAsync<T>(string endpoint, Func<Task<FeedAnswer<T>>> request)
        {
            try
            {
                var answer = await request().ConfigureAwait(false);
                this.Budget.Spend(answer.Calls);
                lock (this.usage)
                {
                    var (requests, calls) = this.usage.GetValueOrDefault(endpoint);
                    this.usage[endpoint] = (requests + 1, calls + answer.Calls);
                }

                Interlocked.Exchange(ref this.failures, 0);
                return answer;
            }
            catch (HttpRequestException exception)
            {
                await this.archive.AddFetchAsync(new ArchiveFetch(endpoint, endpoint, this.clock.GetUtcNow(), null, 0, 0, 0, ArchiveFetchOutcome.Failed, exception.Message), CancellationToken.None).ConfigureAwait(false);
                if (Interlocked.Increment(ref this.failures) >= FailuresInARow)
                {
                    throw new InvalidOperationException($"The vendor failed {FailuresInARow} requests in a row; the last: {exception.Message}", exception);
                }

                return null;
            }
        }

        private Task RecordAsync<T>(string endpoint, FeedAnswer<T> answer, DateOnly? day, int rows, int added, CancellationToken cancellationToken) =>
            this.archive.AddFetchAsync(
                new ArchiveFetch(endpoint, answer.Request, this.clock.GetUtcNow(), day, answer.Calls, rows, added, answer.Found ? ArchiveFetchOutcome.Answered : ArchiveFetchOutcome.NotFound, null),
                cancellationToken);
    }
}
