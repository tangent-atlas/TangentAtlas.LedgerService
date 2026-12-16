// <copyright file="MarketArchiveTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Persistence.Tests
{
    extern alias server;

    using System;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Schema.Eodhd;
    using Microsoft.EntityFrameworkCore;
    using server::AtlasLedger.Server.Market.Archive;
    using Xunit;

    /// <summary>
    /// The market archive in SQL Server (the eodhd schema), on made-up data: nothing is overwritten; the same answer twice
    /// adds nothing; a correction, a removal and a return are each a new row; and the archive reads as it stood at any time.
    /// </summary>
    public sealed class MarketArchiveTests
    {
        private static readonly DateOnly Day = new(2026, 11, 2);

        private static readonly DateTimeOffset First = new(2026, 11, 3, 1, 0, 0, TimeSpan.Zero);

        private static readonly DateTimeOffset Second = First.AddDays(1);

        private static readonly DateTimeOffset Third = First.AddDays(2);

        [Fact]
        public async Task BarsAreKeptOnceCorrectedByANewRowAndReadAsTheyStood()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);

            var bars = Enumerable.Range(0, 3).Select(index => Bar("ABC", Day.AddDays(index), 100m + index)).ToArray();
            Assert.Equal(3, await archive.AddBarsAsync(bars, First, null, cancellationToken));
            Assert.Equal(bars, await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(2), null, cancellationToken));

            // The same answer again adds nothing.
            Assert.Equal(0, await archive.AddBarsAsync(bars, Second, null, cancellationToken));

            // A correction is a new row; the archive as it stood before it still has the old close.
            var corrected = bars[1] with { Close = 150.5m };
            Assert.Equal(1, await archive.AddBarsAsync([corrected], Second, null, cancellationToken));
            Assert.Equal(150.5m, (await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(2), null, cancellationToken))[1].Close);
            Assert.Equal(101m, (await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(2), First, cancellationToken))[1].Close);
            Assert.Empty(await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(2), First.AddSeconds(-1), cancellationToken));

            // A day across listings, as a bulk file gives it; a key sent twice counts once (the last).
            Assert.Equal(2, await archive.AddBarsAsync([Bar("XYZ", Day, 9m), Bar("QRS", Day, 7m), Bar("XYZ", Day, 10m)], Second, null, cancellationToken));
            var day = await archive.ReadDayAsync("US", Day, null, cancellationToken);
            Assert.Equal(["ABC", "QRS", "XYZ"], day.Select(bar => bar.Code));
            Assert.Equal(10m, day.Single(bar => bar.Code == "XYZ").Close);
        }

        [Fact]
        public async Task AWholeFetchMarksWhatTheVendorNoLongerHasAndItCanComeBack()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);

            var bars = Enumerable.Range(0, 4).Select(index => Bar("ABC", Day.AddDays(index), 100m + index)).ToArray();
            await archive.AddBarsAsync(bars, First, null, cancellationToken);
            await archive.AddBarsAsync([Bar("XYZ", Day.AddDays(1), 5m)], First, null, cancellationToken);

            // The series fetched again over days 1-2 without day 2: day 2 goes; days 0 and 3 (outside) and XYZ stay.
            var whole = new ArchiveScope("US", "ABC", Day.AddDays(1), Day.AddDays(2));
            Assert.Equal(1, await archive.AddBarsAsync([bars[1]], Second, whole, cancellationToken));
            Assert.Equal([Day, Day.AddDays(1), Day.AddDays(3)], (await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(3), null, cancellationToken)).Select(bar => bar.Date));
            Assert.Equal(4, (await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(3), First, cancellationToken)).Count);
            Assert.Single(await archive.ReadBarsAsync("XYZ", "US", Day, Day.AddDays(3), null, cancellationToken));

            // Removing again adds nothing; the bar coming back is a new row.
            Assert.Equal(0, await archive.AddBarsAsync([bars[1]], Third, whole, cancellationToken));
            Assert.Equal(1, await archive.AddBarsAsync([bars[2]], Third, null, cancellationToken));
            Assert.Equal(4, (await archive.ReadBarsAsync("ABC", "US", Day, Day.AddDays(3), null, cancellationToken)).Count);
        }

        [Fact]
        public async Task ListingsDividendsSplitsShareCountsAndRatesRoundTrip()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);

            ArchivedListing[] listings =
            [
                new("ABC", "US", "Alpha Bravo Corp", "NYSE", "USA", "USD", "Common Stock", "US0000000001", false),
                new("XYZ", "US", "Xray Yankee Inc", "NASDAQ", "USA", "USD", "Common Stock", null, false),
            ];
            var exchange = new ArchiveScope("US", null);
            Assert.Equal(2, await archive.AddListingsAsync(listings, First, exchange, cancellationToken));

            // The next lists: XYZ delisted, ABC gone from both.
            Assert.Equal(2, await archive.AddListingsAsync([listings[1] with { IsDelisted = true }], Second, exchange, cancellationToken));
            Assert.Equal([listings[1] with { IsDelisted = true }], await archive.ReadListingsAsync("US", null, cancellationToken));
            Assert.Equal(listings, await archive.ReadListingsAsync("US", First, cancellationToken));

            ArchivedDividend[] dividends =
            [
                new("ABC", "US", Day, 0.25m, 0.5m, "USD", Day.AddDays(-20), Day.AddDays(1), Day.AddDays(15), "Quarterly"),
                new("ABC", "US", Day.AddDays(90), 0.26m, 0.26m, "USD", null, null, null, null),
            ];
            await archive.AddDividendsAsync(dividends, First, null, cancellationToken);
            Assert.Equal(dividends, await archive.ReadDividendsAsync("ABC", "US", Day, null, cancellationToken));

            await archive.AddSplitsAsync([new ArchivedSplit("ABC", "US", Day.AddDays(30), "2.000000/1.000000")], First, null, cancellationToken);
            Assert.Equal("2.000000/1.000000", (await archive.ReadSplitsAsync("ABC", "US", Day, null, cancellationToken)).Single().Ratio);

            ArchivedShareCount[] counts = [new("ABC", "US", new DateOnly(2026, 6, 30), ArchivePeriod.Quarterly, 1_000_000m), new("ABC", "US", new DateOnly(2025, 12, 31), ArchivePeriod.Annual, 990_000m)];
            await archive.AddShareCountsAsync(counts, First, new ArchiveScope("US", "ABC"), cancellationToken);
            Assert.Equal(counts.OrderBy(count => count.PeriodEnd), await archive.ReadShareCountsAsync("ABC", "US", null, cancellationToken));

            await archive.AddRatesAsync([new ArchivedRate("TBILL-13W", Day, 0.0405m), new ArchivedRate("TBILL-13W", Day.AddDays(1), 0.0407m)], First, null, cancellationToken);
            Assert.Equal([0.0407m], (await archive.ReadRatesAsync("TBILL-13W", Day.AddDays(1), null, cancellationToken)).Select(rate => rate.Rate));
        }

        [Fact]
        public async Task FundamentalsAreKeptWhenTheyChangeAndReadAsTheyStood()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);

            const string Sections = "General,outstandingShares";
            var before = Encoding.UTF8.GetBytes("""{"General":{"Name":"Alpha Bravo Corp"}}""");
            var after = Encoding.UTF8.GetBytes("""{"General":{"Name":"Alpha Bravo Corporation"}}""");
            Assert.True(await archive.AddFundamentalsAsync(new ArchivedFundamentals("ABC", "US", Sections, First, before), cancellationToken));
            Assert.False(await archive.AddFundamentalsAsync(new ArchivedFundamentals("ABC", "US", Sections, Second, before), cancellationToken));
            Assert.True(await archive.AddFundamentalsAsync(new ArchivedFundamentals("ABC", "US", Sections, Third, after), cancellationToken));

            Assert.Equal(after, (await archive.ReadFundamentalsAsync("ABC", "US", Sections, null, cancellationToken))!.Body);
            var then = await archive.ReadFundamentalsAsync("ABC", "US", Sections, Second, cancellationToken);
            Assert.Equal(before, then!.Body);
            Assert.Equal(First, then.FetchedAt);
            Assert.Null(await archive.ReadFundamentalsAsync("ABC", "US", "General", null, cancellationToken));
        }

        [Fact]
        public async Task CoverageAndFetchesAreKept()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);

            Assert.Null(await archive.GetCoverageAsync(ArchiveSeries.DailyBars, "ABC", "US", cancellationToken));
            var coverage = new ArchiveCoverage(ArchiveSeries.DailyBars, "ABC", "US", Day, Day.AddDays(10), Second, First);
            await archive.SetCoverageAsync(coverage, cancellationToken);
            await archive.SetCoverageAsync(coverage with { Through = Day.AddDays(11), CheckedAt = Third }, cancellationToken);
            Assert.Equal(coverage with { Through = Day.AddDays(11), CheckedAt = Third }, await archive.GetCoverageAsync(ArchiveSeries.DailyBars, "ABC", "US", cancellationToken));

            const string Bulk = "eod-bulk-last-day";
            await archive.AddFetchAsync(new ArchiveFetch(Bulk, "eod-bulk-last-day/US?date=2026-11-02", First, Day, 100, 12000, 12000, ArchiveFetchOutcome.Answered, null), cancellationToken);
            await archive.AddFetchAsync(new ArchiveFetch(Bulk, "eod-bulk-last-day/US?date=2026-11-03", First, Day.AddDays(1), 100, 0, 0, ArchiveFetchOutcome.Failed, "502 Bad Gateway"), cancellationToken);
            await archive.AddFetchAsync(new ArchiveFetch("eod", "eod/ABC.US?from=2019-01-01", First, null, 1, 2000, 2000, ArchiveFetchOutcome.Answered, null), cancellationToken);
            Assert.Equal([Day], await archive.ReadAnsweredDaysAsync(Bulk, Day, Day.AddDays(5), cancellationToken));
        }

        private static ArchivedBar Bar(string code, DateOnly date, decimal close) => new(code, "US", date, close - 1m, close + 1m, close - 2m, close, close * 0.98m, 1_000_000);

        private static async Task<SqlMarketArchive> ArchiveAsync(TestDatabase database, CancellationToken cancellationToken)
        {
            await using (var context = EodhdDbContextFactory.Create(database.ConnectionString))
            {
                await context.Database.MigrateAsync(cancellationToken);
            }

            return new SqlMarketArchive(database.ConnectionString) { RetryDelay = TimeSpan.FromMilliseconds(10) };
        }
    }
}
