// <copyright file="ArchiveRankingSourceTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Persistence.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Schema.Eodhd;
    using Microsoft.EntityFrameworkCore;
    using server::AtlasLedger.Server.Market.Archive;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// The ranking's inputs read from the market archive on made-up data: what the archive lacks is fetched into it once,
    /// within the budget, and a later run reads the same inputs from the archive alone; offline, a missing input stops the
    /// run.  Nothing here is a real price.
    /// </summary>
    public sealed class ArchiveRankingSourceTests
    {
        private static readonly DateOnly HistoryFrom = new(2026, 10, 1);

        private static readonly DateOnly Friday = new(2026, 11, 6);

        [Fact]
        public async Task WhatTheArchiveLacksIsFetchedIntoItOnceAndReadFromItAfterwards()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new Feed();
            var writer = new ArchiveWriter(archive, feed, new CallBudget(1_000));
            var source = new ArchiveRankingSource(archive, writer, HistoryFrom, Friday, Friday);

            // The whole market's closes that day: its bulk file, 100 calls, once.
            var day = await source.GetDayAsync(Friday, cancellationToken);
            Assert.Equal(["AAA", "BRK-B"], day.Select(bar => bar.Code).Order(StringComparer.Ordinal));
            Assert.Empty(await source.GetDayAsync(Friday.AddDays(1), cancellationToken));
            Assert.Equal(["bulk/bars/2026-11-06"], feed.Requests);

            // A company: its whole fundamentals answer, its bars and its splits, 12 calls.
            var company = await source.GetCompanyAsync("AAA", cancellationToken);
            Assert.NotNull(company);
            Assert.Equal("320193", company.Cik);
            Assert.Equal("A Co", company.Name);
            Assert.Equal(HistoryFrom, company.FirstClose);
            var split = Assert.Single(company.Splits);
            Assert.Equal(new DateOnly(2026, 11, 3), split.Date);
            Assert.Equal(2m, split.Ratio);
            Assert.Equal((decimal?)(12m / 13m), split.PriceRatio);
            Assert.Equal(["bulk/bars/2026-11-06", "fundamentals/AAA.US", "eod/AAA.US", "splits/AAA.US"], feed.Requests);
            Assert.Equal(112, writer.Budget.Spent);

            // The vendor's own code is used for a listing whose code the ranking writes otherwise.
            Assert.NotNull(await source.GetCompanyAsync("BRK-B", cancellationToken));
            Assert.Contains("fundamentals/BRK.B.US", feed.Requests);

            // The company's own history restates the day (as the vendor restates volume for later splits); the ranking still
            // reads the day as its bulk file gave it.
            Assert.Equal(16m, (await archive.ReadDayAsync("US", Friday, null, cancellationToken)).Single(bar => bar.Code == "AAA").Close);

            // Read again, from the archive alone: the same inputs, no requests.
            feed.Requests.Clear();
            var offline = new ArchiveRankingSource(archive, null, HistoryFrom, Friday, Friday);
            Assert.Equal(day.OrderBy(bar => bar.Code, StringComparer.Ordinal), (await offline.GetDayAsync(Friday, cancellationToken)).OrderBy(bar => bar.Code, StringComparer.Ordinal));
            Assert.Equal(50m, day.Single(bar => bar.Code == "AAA").Close);
            var again = await offline.GetCompanyAsync("AAA", cancellationToken);
            Assert.NotNull(again);
            Assert.Equal(company.Cik, again.Cik);
            Assert.Equal(company.FirstClose, again.FirstClose);
            Assert.Equal(company.Splits, again.Splits);
            Assert.Equal(company.SharesOn(Friday), again.SharesOn(Friday));
            var online = new ArchiveRankingSource(archive, new ArchiveWriter(archive, feed, new CallBudget(1_000)), HistoryFrom, Friday, Friday);
            Assert.NotNull(await online.GetCompanyAsync("AAA", cancellationToken));
            Assert.Empty(feed.Requests);

            // Offline, what the archive lacks stops the run.
            await Assert.ThrowsAsync<InvalidOperationException>(() => offline.GetDayAsync(Friday.AddDays(-1), cancellationToken));
            await Assert.ThrowsAsync<InvalidOperationException>(() => offline.GetCompanyAsync("CCC", cancellationToken));
        }

        [Fact]
        public async Task ACompanyTheVendorHasNoFundamentalsForIsAskedOnceAndHasNone()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new Feed();
            feed.Missing.Add("fundamentals/ZZZ.US");
            var source = new ArchiveRankingSource(archive, new ArchiveWriter(archive, feed, new CallBudget(1_000)), HistoryFrom, Friday, Friday);
            Assert.Null(await source.GetCompanyAsync("ZZZ", cancellationToken));

            feed.Requests.Clear();
            Assert.Null(await new ArchiveRankingSource(archive, null, HistoryFrom, Friday, Friday).GetCompanyAsync("ZZZ", cancellationToken));
            Assert.Null(await new ArchiveRankingSource(archive, new ArchiveWriter(archive, feed, new CallBudget(1_000)), HistoryFrom, Friday, Friday).GetCompanyAsync("ZZZ", cancellationToken));
            Assert.Empty(feed.Requests);
        }

        [Fact]
        public async Task ARunOutOfBudgetStopsAndTheNextGoesOnFromWhatWasKept()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new Feed();

            // 12 calls for a company: a budget of 5 can't pay for them.
            var poor = new ArchiveRankingSource(archive, new ArchiveWriter(archive, feed, new CallBudget(5)), HistoryFrom, Friday, Friday);
            await Assert.ThrowsAsync<InvalidOperationException>(() => poor.GetCompanyAsync("AAA", cancellationToken));
            Assert.Empty(feed.Requests);

            var writer = new ArchiveWriter(archive, feed, new CallBudget(100));
            Assert.NotNull(await new ArchiveRankingSource(archive, writer, HistoryFrom, Friday, Friday).GetCompanyAsync("AAA", cancellationToken));
            Assert.Equal(12, writer.Budget.Spent);

            // Bars that stop short of a later ranking day are asked for again; the rest is kept.
            feed.Requests.Clear();
            var later = Friday.AddDays(7);
            Assert.NotNull(await new ArchiveRankingSource(archive, new ArchiveWriter(archive, feed, new CallBudget(100)), HistoryFrom, later, later).GetCompanyAsync("AAA", cancellationToken));
            Assert.Equal(["eod/AAA.US", "splits/AAA.US"], feed.Requests);
        }

        [Fact]
        public void TheVendorsSplitRecordsAreReadAsTheVendorSourceReadsThem()
        {
            var splits = ArchiveRankingSource.ParseSplits(
            [
                new ArchivedSplit("AAA", "US", new DateOnly(2024, 6, 10), "10.000000/1.000000"),
                new ArchivedSplit("AAA", "US", new DateOnly(2020, 8, 31), "4:1"),
                new ArchivedSplit("AAA", "US", new DateOnly(2022, 1, 3), "1.000000/1.000000"),
                new ArchivedSplit("AAA", "US", new DateOnly(2023, 1, 3), "nonsense"),
            ]);
            Assert.Equal([new ShareSplit(new DateOnly(2020, 8, 31), 4m), new ShareSplit(new DateOnly(2024, 6, 10), 10m)], splits);
        }

        private static async Task<SqlMarketArchive> ArchiveAsync(TestDatabase database, CancellationToken cancellationToken)
        {
            await using (var context = EodhdDbContextFactory.Create(database.ConnectionString))
            {
                await context.Database.MigrateAsync(cancellationToken);
            }

            return new SqlMarketArchive(database.ConnectionString) { RetryDelay = TimeSpan.FromMilliseconds(10) };
        }

        /// <summary>A vendor with made-up data: two companies trade on the Friday, each with one 2-for-1 split.</summary>
        private sealed class Feed : IArchiveFeed
        {
            public List<string> Requests { get; } = [];

            public HashSet<string> Missing { get; } = [];

            public string Exchange => "US";

            public Task<FeedAnswer<ArchivedBar>> GetBarsAsync(string code, DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
                this.Ask($"eod/{code}.US", 1, [.. Days(from, through).Select(day => new ArchivedBar(code, "US", day, 9m, 11m, 8m, 10m + day.Day, 10m, 100))]);

            public Task<FeedAnswer<ArchivedBar>> GetDayBarsAsync(DateOnly day, CancellationToken cancellationToken) =>
                this.Ask<ArchivedBar>($"bulk/bars/{day:yyyy-MM-dd}", 100, day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? [] : [new ArchivedBar("AAA", "US", day, 9m, 11m, 8m, 50m, 50m, 1_000), new ArchivedBar("BRK.B", "US", day, 9m, 11m, 8m, 400m, 400m, 2_000)]);

            public Task<FeedAnswer<ArchivedDividend>> GetDividendsAsync(string code, DateOnly from, CancellationToken cancellationToken) =>
                this.Ask($"div/{code}.US", 1, Array.Empty<ArchivedDividend>());

            public Task<FeedAnswer<ArchivedDividend>> GetDayDividendsAsync(DateOnly day, CancellationToken cancellationToken) =>
                this.Ask($"bulk/dividends/{day:yyyy-MM-dd}", 100, Array.Empty<ArchivedDividend>());

            public Task<FeedAnswer<ArchivedSplit>> GetSplitsAsync(string code, CancellationToken cancellationToken) =>
                this.Ask($"splits/{code}.US", 1, [new ArchivedSplit(code, "US", new DateOnly(2026, 11, 3), "2.000000/1.000000")]);

            public Task<FeedAnswer<ArchivedSplit>> GetDaySplitsAsync(DateOnly day, CancellationToken cancellationToken) =>
                this.Ask($"bulk/splits/{day:yyyy-MM-dd}", 100, Array.Empty<ArchivedSplit>());

            public Task<FeedAnswer<ArchivedListing>> GetListingsAsync(bool delisted, CancellationToken cancellationToken) =>
                this.Ask<ArchivedListing>($"exchange-symbol-list/US{(delisted ? "?delisted=1" : string.Empty)}", 1, delisted ? Array.Empty<ArchivedListing>() : [new ArchivedListing("AAA", "US", "A Co", "NASDAQ", "USA", "USD", "Common Stock", null, false)]);

            public Task<FeedAnswer<byte[]>> GetFundamentalsAsync(string code, CancellationToken cancellationToken) =>
                this.Ask($"fundamentals/{code}.US", 10, [Encoding.UTF8.GetBytes("""{"General":{"Code":"CODE","Type":"Common Stock","Name":"A Co","Exchange":"NASDAQ","CIK":"0000320193","AddressData":{"Country":"United States"}},"outstandingShares":{"quarterly":{"0":{"dateFormatted":"2026-06-30","shares":1000}}},"SharesStats":{"SharesOutstanding":2000}}""".Replace("CODE", code, StringComparison.Ordinal))]);

            private static IEnumerable<DateOnly> Days(DateOnly from, DateOnly through)
            {
                for (var day = from; day <= through; day = day.AddDays(1))
                {
                    if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
                    {
                        yield return day;
                    }
                }
            }

            private Task<FeedAnswer<T>> Ask<T>(string request, int calls, IReadOnlyList<T> rows)
            {
                this.Requests.Add(request);
                return Task.FromResult(this.Missing.Contains(request) ? new FeedAnswer<T>([], 1, request, false) : new FeedAnswer<T>(rows, calls, request));
            }
        }
    }
}
