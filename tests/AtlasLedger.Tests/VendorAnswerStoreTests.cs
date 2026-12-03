// <copyright file="VendorAnswerStoreTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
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
    using server::AtlasLedger.Server.Market;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// EODHD's answers kept and read first (founder, December 2: "store the raw data … it is much more expensive to keep
    /// using EOD tokens"): a second ask costs nothing, the vendor's "nothing" is kept too, an answer that can change is
    /// asked for again after a week, and the token never reaches the store.
    /// </summary>
    public class VendorAnswerStoreTests
    {
        private static readonly DateOnly Today = new(2026, 12, 2);

        [Theory]
        [InlineData("eod-bulk-last-day/US", "date=2026-09-11", true)] // a past day: for good
        [InlineData("eod/AAPL.US", "from=2024-06-01&to=2024-06-20", true)]
        [InlineData("eod-bulk-last-day/US", "date=2026-12-02", false)] // today: not yet final
        [InlineData("eod/AAPL.US", "from=2026-11-20&to=2026-12-08", false)]
        [InlineData("fundamentals/AAPL.US", "filter=General,outstandingShares,SharesStats", false)]
        [InlineData("splits/AAPL.US", "from=1900-01-01", false)]
        [InlineData("exchange-symbol-list/US", "delisted=1", false)]
        public void AnAnswerAboutDaysThatHaveEndedServesForGood(string path, string query, bool forGood) =>
            Assert.Equal(forGood, EodhdRankingSource.MaxAge(path, query, Today) == TimeSpan.MaxValue);

        [Fact]
        public void AnswersThatCanChangeServeForAWeekAndClosesToTodayForADay()
        {
            Assert.Equal(TimeSpan.FromDays(7), EodhdRankingSource.MaxAge("fundamentals/AAPL.US", "filter=General", Today));
            Assert.Equal(TimeSpan.FromDays(1), EodhdRankingSource.MaxAge("eod/AAPL.US", "from=2026-11-20&to=2026-12-08", Today));
            Assert.Equal(TimeSpan.Zero, EodhdRankingSource.MaxAge("eod-bulk-last-day/US", "date=2026-12-02", Today));
        }

        [Fact]
        public void AKeptBodyComesBackAsItCame()
        {
            var body = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("""{"date":"2026-09-11","close":182.5},""", 200)));
            var kept = SqlVendorAnswerStore.Compress(body);
            Assert.True(kept.Length < body.Length / 5);
            Assert.Equal(body, SqlVendorAnswerStore.Decompress(kept));
        }

        [Fact]
        public async Task ASecondAskIsServedFromTheStoreWithNoRequest()
        {
            var vendor = new StubVendor();
            vendor.Answers["eod-bulk-last-day/US"] = """[{"code":"AAPL","date":"2026-09-11","close":230.0,"volume":1000}]""";
            var (source, store) = Source(vendor);

            var first = await source.GetDayAsync(new DateOnly(2026, 9, 11), CancellationToken.None);
            var second = await source.GetDayAsync(new DateOnly(2026, 9, 11), CancellationToken.None);

            Assert.Equal(first, second);
            Assert.Equal(1, vendor.Requests);
            Assert.Equal(1, source.FromStore);
            Assert.Equal(1, store.Count);
            Assert.DoesNotContain(vendor.Addresses, address => !address.Contains("api_token=", StringComparison.Ordinal));
            var kept = await store.LatestAsync(EodhdRankingSource.StoreSource, "eod-bulk-last-day/US?date=2026-09-11", CancellationToken.None);
            Assert.NotNull(kept);   // kept under the request without the token
        }

        [Fact]
        public async Task TheVendorsNothingIsKeptAndNotAskedForAgain()
        {
            var vendor = new StubVendor();   // answers 404 to everything
            var (source, store) = Source(vendor);

            Assert.Null(await source.GetCompanyAsync("GONE", CancellationToken.None));
            Assert.Null(await source.GetCompanyAsync("GONE", CancellationToken.None));

            Assert.Equal(1, vendor.Requests);
            Assert.Equal(1, store.Count);
        }

        [Fact]
        public async Task AnAnswerThatCanChangeIsAskedForAgainAfterAWeekAndKeptBesideTheOld()
        {
            var vendor = new StubVendor();
            vendor.Answers["exchange-symbol-list/US"] = """[{"Code":"AAPL","Type":"Common Stock","Exchange":"NASDAQ"}]""";
            var clock = new Clock(new DateTimeOffset(2026, 12, 2, 23, 0, 0, TimeSpan.Zero));
            var (source, store) = Source(vendor, clock);

            await source.GetSymbolsAsync(CancellationToken.None);   // current and delisted lists: 2 requests
            clock.Now = clock.Now.AddDays(6);
            await source.GetSymbolsAsync(CancellationToken.None);   // still current
            Assert.Equal(2, vendor.Requests);

            clock.Now = clock.Now.AddDays(2);
            await source.GetSymbolsAsync(CancellationToken.None);   // a week old: asked again
            Assert.Equal(4, vendor.Requests);
            Assert.Equal(4, store.Count);                           // the old answers stay
        }

        [Fact]
        public async Task FreshAsksTheVendorEvenForACurrentAnswer()
        {
            var vendor = new StubVendor();
            vendor.Answers["eod-bulk-last-day/US"] = "[]";
            var (source, _) = Source(vendor);
            source.Fresh = true;

            await source.GetDayAsync(new DateOnly(2026, 9, 11), CancellationToken.None);
            await source.GetDayAsync(new DateOnly(2026, 9, 11), CancellationToken.None);

            Assert.Equal(2, vendor.Requests);
        }

        private static (EodhdRankingSource Source, InMemoryVendorAnswerStore Store) Source(StubVendor vendor, Clock? clock = null)
        {
            var store = new InMemoryVendorAnswerStore();
#pragma warning disable CA2000 // the source's client lives for the test
            var source = new EodhdRankingSource(new HttpClient(vendor), new MarketHistoryOptions { EodhdApiToken = "test-token" })
#pragma warning restore CA2000
            {
                Answers = store,
                Clock = clock ?? new Clock(new DateTimeOffset(2026, 12, 2, 23, 0, 0, TimeSpan.Zero)),
            };
            return (source, store);
        }

        /// <summary>A stand-in for EODHD: an answer by endpoint path, 404 for anything else.</summary>
        private sealed class StubVendor : HttpMessageHandler
        {
            public Dictionary<string, string> Answers { get; } = new(StringComparer.Ordinal);

            public List<string> Addresses { get; } = [];

            public int Requests => this.Addresses.Count;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var address = request.RequestUri!.ToString();
                this.Addresses.Add(address);
                var path = request.RequestUri.AbsolutePath["/api/".Length..];
                return Task.FromResult(this.Answers.TryGetValue(path, out var body)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            }
        }

        /// <summary>A clock the test moves.</summary>
        private sealed class Clock(DateTimeOffset now) : TimeProvider
        {
            public DateTimeOffset Now { get; set; } = now;

            public override DateTimeOffset GetUtcNow() => this.Now;
        }
    }
}
