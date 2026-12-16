// <copyright file="ArchiveWriterTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Persistence.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Schema.Eodhd;
    using Microsoft.EntityFrameworkCore;
    using server::AtlasLedger.Server.Market;
    using server::AtlasLedger.Server.Market.Archive;
    using Xunit;

    /// <summary>
    /// The archive's writer on made-up data: it fetches only what the archive lacks, stops at its call budget and goes on
    /// where it stopped, fills a gap by the same rule as keeping up, records the requests that fail and asks again, and
    /// reads the vendor's answers into the archive's records.  Nothing here is a real price.
    /// </summary>
    public sealed class ArchiveWriterTests
    {
        private static readonly DateOnly Monday = new(2026, 11, 2);

        private static readonly DateOnly Friday = new(2026, 11, 6);

        [Fact]
        public async Task DaysAreFilledWithinTheBudgetAndTheNextRunGoesOn()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();

            // Five market days at 300 calls a day: a budget of 700 pays for two.
            var first = new ArchiveWriter(archive, feed, new CallBudget(700));
            var progress = await first.FillDaysAsync(Monday, Friday, false, cancellationToken);
            Assert.Equal(new FillProgress(2, 3), progress);
            Assert.Equal(600, first.Budget.Spent);
            Assert.Equal([Monday, Monday.AddDays(1)], (await archive.ReadAnsweredDaysAsync(ArchiveWriter.BarsEndpoint, Monday, Friday, cancellationToken)).Order());

            // The next run fetches only the three days left.
            feed.Requests.Clear();
            var second = new ArchiveWriter(archive, feed, new CallBudget(10_000));
            Assert.Equal(new FillProgress(3, 0), await second.FillDaysAsync(Monday, Friday, false, cancellationToken));
            Assert.Equal(9, feed.Requests.Count);
            Assert.DoesNotContain(feed.Requests, request => request.Contains("2026-11-02", StringComparison.Ordinal) || request.Contains("2026-11-03", StringComparison.Ordinal));

            // Everything is there, and a run with nothing missing spends nothing.
            Assert.Equal(2, (await archive.ReadDayAsync("US", Friday, null, cancellationToken)).Count);
            feed.Requests.Clear();
            var third = new ArchiveWriter(archive, feed, new CallBudget(10_000));
            Assert.Equal(new FillProgress(0, 0), await third.FillDaysAsync(Monday, Friday, false, cancellationToken));
            Assert.Empty(feed.Requests);
            Assert.Equal(0, third.Budget.Spent);
        }

        [Fact]
        public async Task AGapInTheMiddleIsFilledAndNothingElseIsFetched()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();
            await new ArchiveWriter(archive, feed, new CallBudget(10_000)).FillDaysAsync(Monday, Monday.AddDays(1), false, cancellationToken);
            await new ArchiveWriter(archive, feed, new CallBudget(10_000)).FillDaysAsync(Monday.AddDays(3), Friday, false, cancellationToken);

            // The server was down for Wednesday.
            feed.Requests.Clear();
            var writer = new ArchiveWriter(archive, feed, new CallBudget(10_000));
            Assert.Equal([Monday.AddDays(2)], await writer.MissingDaysAsync(Monday, Friday, cancellationToken));
            Assert.Equal(new FillProgress(1, 0), await writer.FillDaysAsync(Monday, Friday, false, cancellationToken));
            Assert.Equal(3, feed.Requests.Count);
            Assert.All(feed.Requests, request => Assert.Contains("2026-11-04", request, StringComparison.Ordinal));
        }

        [Fact]
        public async Task AFetchAgainAddsOnlyWhatDiffers()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();
            await new ArchiveWriter(archive, feed, new CallBudget(10_000)).FillDaysAsync(Monday, Monday, false, cancellationToken);

            // The vendor corrects one close.
            feed.Correction = 99m;
            var writer = new ArchiveWriter(archive, feed, new CallBudget(10_000));
            Assert.Equal(new FillProgress(1, 0), await writer.FillDaysAsync(Monday, Monday, true, cancellationToken));
            var day = await archive.ReadDayAsync("US", Monday, null, cancellationToken);
            Assert.Equal(99m, day.Single(bar => bar.Code == "AAA").Close);
            Assert.Equal(12m, day.Single(bar => bar.Code == "BBB").Close);
        }

        [Fact]
        public async Task HistoryIsFetchedOncePerListingAndResumesWithinTheBudget()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();
            var listings = new ArchiveWriter(archive, feed, new CallBudget(10));
            Assert.Equal(4, await listings.FillListingsAsync(cancellationToken));
            Assert.Equal(2, listings.Budget.Spent);

            // Four listings, three of the kind wanted, three calls each: 7 calls pays for two listings.
            var types = new HashSet<string>(["Common Stock"], StringComparer.OrdinalIgnoreCase);
            var from = new DateOnly(2026, 11, 1);
            var first = new ArchiveWriter(archive, feed, new CallBudget(7));
            Assert.Equal(new FillProgress(2, 1), await first.BackfillAsync(from, Friday, types, null, cancellationToken));
            Assert.Equal(6, first.Budget.Spent);
            Assert.Equal(5, (await archive.ReadBarsAsync("AAA", "US", from, Friday, null, cancellationToken)).Count);
            Assert.Single(await archive.ReadDividendsAsync("AAA", "US", from, null, cancellationToken));
            Assert.Single(await archive.ReadSplitsAsync("AAA", "US", from, null, cancellationToken));

            // The next run asks only for the listing left; the one delisted listing, DDD, is last of the three.
            feed.Requests.Clear();
            var second = new ArchiveWriter(archive, feed, new CallBudget(100));
            Assert.Equal(new FillProgress(1, 0), await second.BackfillAsync(from, Friday, types, null, cancellationToken));
            Assert.Equal(3, feed.Requests.Count);
            Assert.All(feed.Requests, request => Assert.Contains("DDD", request, StringComparison.Ordinal));

            // And nothing more.
            feed.Requests.Clear();
            Assert.Equal(new FillProgress(0, 0), await new ArchiveWriter(archive, feed, new CallBudget(100)).BackfillAsync(from, Friday, types, null, cancellationToken));
            Assert.Empty(feed.Requests);
        }

        [Fact]
        public async Task FundamentalsAreKeptAsTheyCameWithTheirShareCounts()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();
            var writer = new ArchiveWriter(archive, feed, new CallBudget(25));

            // 10 calls each: 25 pays for two of three.
            Assert.Equal(new FillProgress(2, 1), await writer.FillFundamentalsAsync(["AAA", "BBB", "CCC"], false, cancellationToken));
            var kept = await archive.ReadFundamentalsAsync("AAA", "US", ArchiveWriter.AllSections, null, cancellationToken);
            Assert.NotNull(kept);
            Assert.Equal(FakeFeed.FundamentalsFor("AAA"), kept.Body);
            Assert.Equal([new DateOnly(2026, 3, 31), new DateOnly(2026, 6, 30)], (await archive.ReadShareCountsAsync("AAA", "US", null, cancellationToken)).Where(count => count.Period == ArchivePeriod.Quarterly).Select(count => count.PeriodEnd));

            // Those kept aren't asked for again; the same answer fetched again adds nothing.
            feed.Requests.Clear();
            var next = new ArchiveWriter(archive, feed, new CallBudget(100));
            Assert.Equal(new FillProgress(1, 0), await next.FillFundamentalsAsync(["AAA", "BBB", "CCC"], false, cancellationToken));
            Assert.Equal(["fundamentals/CCC.US"], feed.Requests);
            var again = new ArchiveWriter(archive, feed, new CallBudget(100));
            Assert.Equal(new FillProgress(1, 0), await again.FillFundamentalsAsync(["AAA"], true, cancellationToken));
        }

        [Fact]
        public async Task AFailedRequestIsRecordedAskedAgainNextRunAndTenInARowStopTheRun()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();
            await new ArchiveWriter(archive, feed, new CallBudget(10)).FillListingsAsync(cancellationToken);

            // One request fails: its series isn't covered, the others are, and the failure is on record.
            var from = new DateOnly(2026, 11, 1);
            var types = new HashSet<string>(["Common Stock"], StringComparer.OrdinalIgnoreCase);
            feed.Failing.Add("splits/AAA.US");
            await new ArchiveWriter(archive, feed, new CallBudget(100)).BackfillAsync(from, Friday, types, null, cancellationToken);
            Assert.NotNull(await archive.GetCoverageAsync(ArchiveSeries.DailyBars, "AAA", "US", cancellationToken));
            Assert.Null(await archive.GetCoverageAsync(ArchiveSeries.Splits, "AAA", "US", cancellationToken));
            await using (var context = EodhdDbContextFactory.Create(database.ConnectionString))
            {
                var failed = await context.Fetches.SingleAsync(fetch => fetch.Outcome == EodhdFetchOutcome.Failed, cancellationToken);
                Assert.Equal("splits", failed.Endpoint);
                Assert.DoesNotContain("api_token", failed.Message ?? string.Empty, StringComparison.Ordinal);
            }

            // Next run, the vendor is back: only that series is asked for.
            feed.Failing.Clear();
            feed.Requests.Clear();
            await new ArchiveWriter(archive, feed, new CallBudget(100)).BackfillAsync(from, Friday, types, null, cancellationToken);
            Assert.Equal(["splits/AAA.US"], feed.Requests);

            // A vendor that fails everything stops the run instead of burning through it.
            feed.FailEverything = true;
            var days = new ArchiveWriter(archive, feed, new CallBudget(100_000));
            await Assert.ThrowsAsync<InvalidOperationException>(() => days.FillDaysAsync(Monday, Monday.AddDays(40), false, cancellationToken));
        }

        [Fact]
        public async Task TheServicesPassStaysWithinTheDaysBudgetAndListsOnceADay()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var database = await TestDatabase.CreateAsync(cancellationToken: cancellationToken);
            var archive = await ArchiveAsync(database, cancellationToken);
            var feed = new FakeFeed();
            var service = new ArchiveService(
                archive,
                feed,
                Microsoft.Extensions.Options.Options.Create(new MarketArchiveOptions { DailyCallBudget = 1_000, RefreshInterval = TimeSpan.FromDays(3650) }),
                Microsoft.Extensions.Options.Options.Create(new MarketHistoryOptions()),
                TimeProvider.System,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<ArchiveService>.Instance);

            // Two symbol lists (2 calls), then days at 300 calls each, never past the budget; the refresh waits its week.
            var first = await service.PassAsync(cancellationToken);
            Assert.InRange(first, 902, 1_000);
            Assert.Equal(4, (await archive.ReadListingsAsync("US", null, cancellationToken)).Count);

            // The budget is spent for the day: the next pass asks for nothing, and doesn't list again.
            feed.Requests.Clear();
            Assert.Equal(0, await service.PassAsync(cancellationToken));
            Assert.Empty(feed.Requests);
        }

        [Fact]
        public async Task TheFeedReadsTheVendorsAnswersIntoTheArchivesRecordsAndCountsItsCalls()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var handler = new StubHandler();
            using var httpClient = new HttpClient(handler);
            var feed = new EodhdArchiveFeed(httpClient, new MarketHistoryOptions { EodhdApiToken = "made-up-token" }) { RetryDelay = TimeSpan.Zero };

            // A day's bulk file: only rows of that day count (a closed day answers with the last day open); a row with no close is left out.
            handler.Answer("eod-bulk-last-day/US?date=2026-11-02", """
                [{"code":"AAA","exchange_short_name":"US","date":"2026-11-02","open":9.5,"high":10.5,"low":9,"close":10,"adjusted_close":9.9,"volume":1000},
                 {"code":"BBB","date":"2026-10-30","close":5,"volume":10},
                 {"code":"CCC","date":"2026-11-02","close":null,"volume":10}]
                """);
            var day = await feed.GetDayBarsAsync(Monday, cancellationToken);
            Assert.Equal(100, day.Calls);
            Assert.Equal([new ArchivedBar("AAA", "US", Monday, 9.5m, 10.5m, 9m, 10m, 9.9m, 1000)], day.Rows);

            // A listing's own rows take the listing's code; a dividend keeps its dates and its adjusted and declared amounts.
            handler.Answer("div/AAA.US?from=2026-11-01", """
                [{"date":"2026-11-05","declarationDate":"2026-10-20","recordDate":"2026-11-06","paymentDate":"2026-11-20","period":"Quarterly","value":0.25,"unadjustedValue":0.5,"currency":"USD"},
                 {"date":"2026-08-05","value":0,"currency":"USD"}]
                """);
            var dividends = await feed.GetDividendsAsync("AAA", new DateOnly(2026, 11, 1), cancellationToken);
            Assert.Equal(1, dividends.Calls);
            Assert.Equal([new ArchivedDividend("AAA", "US", new DateOnly(2026, 11, 5), 0.25m, 0.5m, "USD", new DateOnly(2026, 10, 20), new DateOnly(2026, 11, 6), new DateOnly(2026, 11, 20), "Quarterly")], dividends.Rows);

            // A split's ratio stays as the vendor writes it.
            handler.Answer("splits/AAA.US?from=1900-01-01", """[{"date":"2026-06-01","split":"2.000000/1.000000"}]""");
            Assert.Equal([new ArchivedSplit("AAA", "US", new DateOnly(2026, 6, 1), "2.000000/1.000000")], (await feed.GetSplitsAsync("AAA", cancellationToken)).Rows);

            // The delisted list is its own request.
            handler.Answer("exchange-symbol-list/US?delisted=1", """[{"Code":"ZZZ","Name":"Gone Inc","Country":"USA","Exchange":"NYSE","Currency":"USD","Type":"Common Stock","Isin":null}]""");
            Assert.Equal([new ArchivedListing("ZZZ", "US", "Gone Inc", "NYSE", "USA", "USD", "Common Stock", null, true)], (await feed.GetListingsAsync(true, cancellationToken)).Rows);

            // Fundamentals cost 10 calls and come back whole; nothing is found for what the vendor doesn't have.
            handler.Answer("fundamentals/AAA.US", """{"General":{"Code":"AAA"}}""");
            var fundamentals = await feed.GetFundamentalsAsync("AAA", cancellationToken);
            Assert.Equal(10, fundamentals.Calls);
            Assert.Equal("""{"General":{"Code":"AAA"}}""", Encoding.UTF8.GetString(fundamentals.Rows.Single()));
            var none = await feed.GetBarsAsync("NONE", Monday, Friday, cancellationToken);
            Assert.False(none.Found);
            Assert.Empty(none.Rows);

            // A server error is asked again; a refusal says which request without the token.
            handler.Fail("eod/BAD.US?from=2026-11-02&to=2026-11-06", HttpStatusCode.Forbidden);
            var exception = await Assert.ThrowsAsync<HttpRequestException>(() => feed.GetBarsAsync("BAD", Monday, Friday, cancellationToken));
            Assert.Contains("eod/BAD.US", exception.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("made-up-token", exception.Message, StringComparison.Ordinal);
            handler.Answer("eod/FLAKY.US?from=2026-11-02&to=2026-11-06", "[]", failuresFirst: 2);
            Assert.True((await feed.GetBarsAsync("FLAKY", Monday, Friday, cancellationToken)).Found);
        }

        private static async Task<SqlMarketArchive> ArchiveAsync(TestDatabase database, CancellationToken cancellationToken)
        {
            await using (var context = EodhdDbContextFactory.Create(database.ConnectionString))
            {
                await context.Database.MigrateAsync(cancellationToken);
            }

            return new SqlMarketArchive(database.ConnectionString) { RetryDelay = TimeSpan.FromMilliseconds(10) };
        }

        /// <summary>A vendor with made-up data: two companies' days, four listings, one dividend and one split each.</summary>
        private sealed class FakeFeed : IArchiveFeed
        {
            public List<string> Requests { get; } = [];

            public HashSet<string> Failing { get; } = [];

            public bool FailEverything { get; set; }

            public decimal? Correction { get; set; }

            public string Exchange => "US";

            public static byte[] FundamentalsFor(string code) => Encoding.UTF8.GetBytes("""{"General":{"Code":"CODE"},"outstandingShares":{"quarterly":{"0":{"dateFormatted":"2026-03-31","shares":1000},"1":{"dateFormatted":"2026-06-30","shares":1100}},"annual":{"0":{"dateFormatted":"2025-12-31","shares":900}}}}""".Replace("CODE", code, StringComparison.Ordinal));

            public Task<FeedAnswer<ArchivedBar>> GetBarsAsync(string code, DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
                this.Ask($"eod/{code}.US", 1, [.. Days(from, through).Select(day => new ArchivedBar(code, "US", day, 9m, 11m, 8m, 10m + day.Day, 10m, 100))]);

            public Task<FeedAnswer<ArchivedBar>> GetDayBarsAsync(DateOnly day, CancellationToken cancellationToken) =>
                this.Ask($"bulk/bars/{day:yyyy-MM-dd}", 100, [new ArchivedBar("AAA", "US", day, 9m, 11m, 8m, this.Correction ?? 10m + day.Day, 10m, 100), new ArchivedBar("BBB", "US", day, 9m, 11m, 8m, 10m + day.Day, 10m, 100)]);

            public Task<FeedAnswer<ArchivedDividend>> GetDividendsAsync(string code, DateOnly from, CancellationToken cancellationToken) =>
                this.Ask($"div/{code}.US", 1, [new ArchivedDividend(code, "US", from.AddDays(3), 0.25m, 0.25m, "USD", null, null, null, null)]);

            public Task<FeedAnswer<ArchivedDividend>> GetDayDividendsAsync(DateOnly day, CancellationToken cancellationToken) =>
                this.Ask($"bulk/dividends/{day:yyyy-MM-dd}", 100, Array.Empty<ArchivedDividend>());

            public Task<FeedAnswer<ArchivedSplit>> GetSplitsAsync(string code, CancellationToken cancellationToken) =>
                this.Ask($"splits/{code}.US", 1, [new ArchivedSplit(code, "US", new DateOnly(2026, 11, 3), "2.000000/1.000000")]);

            public Task<FeedAnswer<ArchivedSplit>> GetDaySplitsAsync(DateOnly day, CancellationToken cancellationToken) =>
                this.Ask($"bulk/splits/{day:yyyy-MM-dd}", 100, Array.Empty<ArchivedSplit>());

            public Task<FeedAnswer<ArchivedListing>> GetListingsAsync(bool delisted, CancellationToken cancellationToken)
            {
                ArchivedListing[] rows = delisted
                    ? [new ArchivedListing("DDD", "US", "Delisted Co", "NYSE", "USA", "USD", "Common Stock", null, true)]
                    : [new ArchivedListing("AAA", "US", "A Co", "NASDAQ", "USA", "USD", "Common Stock", null, false), new ArchivedListing("BBB", "US", "B Co", "NYSE", "USA", "USD", "Common Stock", null, false), new ArchivedListing("EEE", "US", "An Fund", "NYSE ARCA", "USA", "USD", "ETF", null, false)];
                return this.Ask($"exchange-symbol-list/US{(delisted ? "?delisted=1" : string.Empty)}", 1, rows);
            }

            public Task<FeedAnswer<byte[]>> GetFundamentalsAsync(string code, CancellationToken cancellationToken) =>
                this.Ask($"fundamentals/{code}.US", 10, [FundamentalsFor(code)]);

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
                if (this.FailEverything || this.Failing.Contains(request))
                {
                    throw new HttpRequestException($"EODHD {request}: 500 Server Error.");
                }

                return Task.FromResult(new FeedAnswer<T>(rows, calls, request));
            }
        }

        /// <summary>A made-up EODHD at the end of an <see cref="HttpClient"/>: answers by path and query, whatever the token.</summary>
        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Dictionary<string, (HttpStatusCode Status, string Body, int Failures)> answers = new(StringComparer.Ordinal);

            public void Answer(string request, string body, int failuresFirst = 0) => this.answers[request] = (HttpStatusCode.OK, body, failuresFirst);

            public void Fail(string request, HttpStatusCode status) => this.answers[request] = (status, string.Empty, 0);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var query = string.Join('&', request.RequestUri!.Query.TrimStart('?').Split('&').Where(pair => !pair.StartsWith("api_token=", StringComparison.Ordinal) && pair != "fmt=json"));
                var key = request.RequestUri.AbsolutePath.Replace("/api/", string.Empty, StringComparison.Ordinal).TrimStart('/') + (query.Length > 0 ? "?" + query : string.Empty);
                if (!this.answers.TryGetValue(key, out var answer))
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
                }

                if (answer.Failures > 0)
                {
                    this.answers[key] = answer with { Failures = answer.Failures - 1 };
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                return Task.FromResult(new HttpResponseMessage(answer.Status) { Content = new StringContent(answer.Body, Encoding.UTF8, "application/json") });
            }
        }
    }
}
