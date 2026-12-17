// <copyright file="ArchiveRankingSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Market.Archive;

    /// <summary>
    /// The ranking's inputs read from the market archive (the <c>eodhd</c> schema), never from the vendor directly: the
    /// whole market's closes on the day (the bulk file kept for it, companies since delisted among them), the symbol lists,
    /// and each company's whole fundamentals answer, daily bars and splits.  What the archive lacks is first fetched into it
    /// by the archive's one writer (<see cref="ArchiveWriter"/>), within its call budget, so every input a ranking used is
    /// kept, and a ranking run again later reads exactly what it read the first time.  Without a writer (offline) a missing
    /// input stops the run and names what to fill.
    /// <para>
    /// The listing's first close is the first bar the archive keeps from <see cref="HistoryFrom"/>: the seasoning rule only
    /// asks whether the listing traded on or before a day a year before the ranking day, which that answers exactly for any
    /// ranking day whose seasoning day is on or after <see cref="HistoryFrom"/>.
    /// </para>
    /// </summary>
    public sealed class ArchiveRankingSource : IRankingSource
    {
        /// <summary>EODHD's exchange for every US listing.</summary>
        public const string Exchange = "US";

        private readonly IMarketArchive archive;
        private readonly ArchiveWriter? writer;
        private readonly ConcurrentDictionary<string, string> vendorCodes = new(StringComparer.Ordinal);

        /// <summary>
        /// Initializes a new instance of the <see cref="ArchiveRankingSource"/> class.
        /// </summary>
        /// <param name="archive">The archive.</param>
        /// <param name="writer">The archive's writer, which fetches what the archive lacks; null to read only what is kept.</param>
        /// <param name="historyFrom">The first day of each company's bars the ranking needs.</param>
        /// <param name="through">The last day of each company's bars the ranking needs: the run's last ranking day.</param>
        /// <param name="latest">The latest published close: how far a series is asked for when it is asked.</param>
        public ArchiveRankingSource(IMarketArchive archive, ArchiveWriter? writer, DateOnly historyFrom, DateOnly through, DateOnly latest)
        {
            this.archive = archive ?? throw new ArgumentNullException(nameof(archive));
            this.writer = writer;
            this.HistoryFrom = historyFrom;
            this.Through = through;
            this.Latest = latest < through ? through : latest;
        }

        /// <summary>Gets the first day of each company's bars the ranking needs.</summary>
        public DateOnly HistoryFrom { get; }

        /// <summary>Gets the last day of each company's bars the ranking needs.</summary>
        public DateOnly Through { get; }

        /// <summary>Gets the latest published close.</summary>
        public DateOnly Latest { get; }

        /// <summary>Gets or sets the first day a split is checked against the closes around it (as <see cref="EodhdRankingSource"/>).</summary>
        public DateOnly SplitEvidenceFrom { get; set; } = new(2020, 1, 1);

        /// <summary>Gets or sets the time the archive is read as of; null reads it as it stands.</summary>
        public DateTimeOffset? AsOf { get; set; }

        /// <summary>
        /// Reads the vendor's split records as the archive keeps them ("8.000000/1.000000"; "8:1" is read too).  A ratio of 1
        /// is no split; a day recorded twice counts once (the first record).
        /// </summary>
        /// <param name="splits">The records.</param>
        /// <returns>The splits, oldest first, without their price evidence.</returns>
        public static IReadOnlyList<ShareSplit> ParseSplits(IEnumerable<ArchivedSplit> splits)
        {
            ArgumentNullException.ThrowIfNull(splits);
            var result = new List<ShareSplit>();
            foreach (var row in splits)
            {
                var parts = row.Ratio.Split('/', ':');
                if (parts.Length == 2
                    && decimal.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var newShares)
                    && decimal.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var oldShares)
                    && newShares > 0m && oldShares > 0m && newShares != oldShares)
                {
                    result.Add(new ShareSplit(row.Date, newShares / oldShares));
                }
            }

            return [.. result.DistinctBy(split => split.Date).OrderBy(split => split.Date)];
        }

        /// <summary>
        /// The raw close the trading day before a day ÷ the raw close that day (or the first after it), from the closes ten
        /// days before to six after, as <see cref="EodhdRankingSource.PriceRatio"/> asks the vendor for them.
        /// </summary>
        /// <param name="bars">The listing's bars.</param>
        /// <param name="day">The day.</param>
        /// <returns>The ratio, or null when there is no close on either side.</returns>
        public static decimal? PriceRatio(IReadOnlyList<ArchivedBar> bars, DateOnly day)
        {
            ArgumentNullException.ThrowIfNull(bars);
            var first = day.AddDays(-10);
            var last = day.AddDays(6);
            var closes = bars.Where(bar => bar.Date >= first && bar.Date <= last && bar.Close > 0m).OrderBy(bar => bar.Date).ToList();
            var before = closes.LastOrDefault(bar => bar.Date < day);
            var after = closes.FirstOrDefault(bar => bar.Date >= day);
            return before is not null && after is not null ? before.Close / after.Close : null;
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<DailyBar>> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                return [];
            }

            var answeredAt = await this.archive.ReadAnsweredAtAsync(ArchiveWriter.BarsEndpoint, day, cancellationToken).ConfigureAwait(false);
            if (answeredAt is null)
            {
                if (this.writer is null)
                {
                    throw new InvalidOperationException($"The archive keeps no closes of the whole market for {day:yyyy-MM-dd} (its bulk file): rank without --offline to fetch them into it.");
                }

                if (!await this.writer.FillDayBarsAsync(day, cancellationToken).ConfigureAwait(false))
                {
                    throw new InvalidOperationException($"The closes of the whole market for {day:yyyy-MM-dd} couldn't be fetched into the archive ({this.writer.Budget.Remaining:N0} calls left of the run's budget): run again, with a larger --budget if it ran out.");
                }

                answeredAt = await this.archive.ReadAnsweredAtAsync(ArchiveWriter.BarsEndpoint, day, cancellationToken).ConfigureAwait(false);
            }

            // The day as its bulk file gave it: the archive as it stood when the file was kept, before any listing's history
            // fetched later could restate the day (the vendor restates past volume for later splits).  A day the market was
            // closed keeps no bars dated that day: empty, and the ranking looks a day earlier.
            var asOf = this.AsOf is { } limit && limit < answeredAt ? limit : answeredAt;
            var bars = await this.archive.ReadDayAsync(Exchange, day, asOf, cancellationToken).ConfigureAwait(false);
            var result = new List<DailyBar>(bars.Count);
            foreach (var bar in bars)
            {
                var code = Code(bar.Code);
                if (code.Length > 0)
                {
                    this.vendorCodes.TryAdd(code, bar.Code);
                    result.Add(new DailyBar(code, bar.Close, bar.Volume));
                }
            }

            return [.. result.DistinctBy(bar => bar.Code)];
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyDictionary<string, VendorSymbol>> GetSymbolsAsync(CancellationToken cancellationToken)
        {
            var listings = await this.archive.ReadListingsAsync(Exchange, this.AsOf, cancellationToken).ConfigureAwait(false);
            if (listings.Count == 0 && this.writer is not null)
            {
                await this.writer.FillListingsAsync(cancellationToken).ConfigureAwait(false);
                listings = await this.archive.ReadListingsAsync(Exchange, this.AsOf, cancellationToken).ConfigureAwait(false);
            }

            if (listings.Count == 0)
            {
                throw new InvalidOperationException("The archive keeps no symbol lists: rank without --offline (or run tools\\Fill-Archive.ps1 -Steps listings) to fetch them into it.");
            }

            // A code on both of the vendor's lists is kept as its delisted self, judged by its type alone.
            var symbols = new Dictionary<string, VendorSymbol>(StringComparer.Ordinal);
            foreach (var listing in listings)
            {
                var code = Code(listing.Code);
                if (code.Length > 0)
                {
                    this.vendorCodes.TryAdd(code, listing.Code);
                    symbols.TryAdd(code, new VendorSymbol(code, listing.Type, listing.Venue, listing.IsDelisted));
                }
            }

            return symbols;
        }

        /// <inheritdoc/>
        public async Task<CompanyFacts?> GetCompanyAsync(string code, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(code);
            var vendor = this.vendorCodes.GetValueOrDefault(code) ?? code;
            await this.EnsureCompanyAsync(vendor, cancellationToken).ConfigureAwait(false);
            var fundamentals = await this.archive.ReadFundamentalsAsync(vendor, Exchange, ArchiveWriter.AllSections, this.AsOf, cancellationToken).ConfigureAwait(false);
            if (fundamentals is null)
            {
                return null;   // asked, and the vendor has none
            }

            using var document = JsonDocument.Parse(fundamentals.Body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("General", out var general))
            {
                return null;
            }

            var bars = await this.archive.ReadBarsAsync(vendor, Exchange, this.HistoryFrom, this.Latest, this.AsOf, cancellationToken).ConfigureAwait(false);
            DateOnly? firstClose = bars.Where(bar => bar.Close > 0m).Select(bar => (DateOnly?)bar.Date).Min();
            var records = await this.archive.ReadSplitsAsync(vendor, Exchange, new DateOnly(1900, 1, 1), this.AsOf, cancellationToken).ConfigureAwait(false);
            var splits = ParseSplits(records)
                .Select(split => split.Date < this.SplitEvidenceFrom ? split : split with { PriceRatio = PriceRatio(bars, split.Date) })
                .ToList();
            return EodhdRankingSource.ParseCompany(code, general, Property(root, "outstandingShares"), firstClose, splits, Property(root, "SharesStats"));
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<RawClose>> GetClosesAsync(string code, DateOnly first, DateOnly last, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(code);
            var vendor = this.vendorCodes.GetValueOrDefault(code) ?? code;
            await this.EnsureCompanyAsync(vendor, cancellationToken).ConfigureAwait(false);
            var bars = await this.archive.ReadBarsAsync(vendor, Exchange, first, last, this.AsOf, cancellationToken).ConfigureAwait(false);
            return [.. bars.Where(bar => bar.Close > 0m).OrderBy(bar => bar.Date).Select(bar => new RawClose(bar.Date, bar.Close))];
        }

        private static string Code(string code) => code.Trim().Replace('.', '-').ToUpperInvariant();

        private static JsonElement Property(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

        /// <summary>Fetches into the archive what it lacks of a company, or, offline, stops the run naming it.</summary>
        private async Task EnsureCompanyAsync(string vendor, CancellationToken cancellationToken)
        {
            if (this.writer is null)
            {
                var missing = await this.MissingAsync(vendor, cancellationToken).ConfigureAwait(false);
                if (missing.Count > 0)
                {
                    throw new InvalidOperationException($"The archive lacks {vendor}'s {string.Join(" and ", missing)} from {this.HistoryFrom:yyyy-MM-dd} to {this.Through:yyyy-MM-dd}: rank without --offline to fetch them into it.");
                }

                return;
            }

            if (!await this.writer.FillCompanyAsync(vendor, this.HistoryFrom, this.Through, this.Latest, cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"{vendor}'s data couldn't be fetched into the archive ({this.writer.Budget.Remaining:N0} calls left of the run's budget): run again, with a larger --budget if it ran out.  What was fetched is kept.");
            }
        }

        private async Task<IReadOnlyList<string>> MissingAsync(string vendor, CancellationToken cancellationToken)
        {
            var missing = new List<string>();
            if (await this.archive.GetCoverageAsync(ArchiveSeries.Fundamentals, vendor, Exchange, cancellationToken).ConfigureAwait(false) is null
                && await this.archive.ReadFundamentalsAsync(vendor, Exchange, ArchiveWriter.AllSections, null, cancellationToken).ConfigureAwait(false) is null)
            {
                missing.Add("fundamentals");
            }

            foreach (var series in new[] { ArchiveSeries.DailyBars, ArchiveSeries.Splits })
            {
                var coverage = await this.archive.GetCoverageAsync(series, vendor, Exchange, cancellationToken).ConfigureAwait(false);
                if (coverage is null || coverage.From > this.HistoryFrom || coverage.Through < this.Through)
                {
                    missing.Add(series == ArchiveSeries.DailyBars ? "daily bars" : "splits");
                }
            }

            return missing;
        }
    }
}
