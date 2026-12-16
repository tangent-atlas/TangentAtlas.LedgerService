// <copyright file="PlayMoneyDayTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging.Abstractions;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service.Market;
    using TangentAtlas.PlayMoney.Service.Storage;
    using Xunit;

    /// <summary>The Brokerage's day: the morning load, prices moving only in the day, and the close settled at four.</summary>
    public sealed class PlayMoneyDayTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task PricesMoveOnlyFromNineToFour()
        {
            var fixture = new PlayMoneyFixture();
            var engine = Engine(fixture, null, null);

            fixture.SetTime(new TimeOnly(8, 30));
            await engine.TickAsync(Token);
            var early = fixture.Book.LastPrices().ToDictionary();
            fixture.SetTime(new TimeOnly(10, 0));
            await engine.TickAsync(Token);
            var inTheDay = fixture.Book.LastPrices().ToDictionary();

            Assert.Equal(100m, early["PM-AAA"]);
            Assert.NotEqual(early, inTheDay);
            Assert.All(inTheDay.Values, p => Assert.InRange(p, 40m, 110m));
        }

        [Fact]
        public async Task AtFourTheMarketOnCloseOrdersFill()
        {
            var fixture = new PlayMoneyFixture();
            var engine = Engine(fixture, null, null);
            fixture.SetTime(new TimeOnly(15, 0));
            var previews = await fixture.Broker.PreviewAsync(fixture.Connection, fixture.Account, [new BrokerOrderRequest("moc-1", "PM-BBB", BrokerSide.Buy, 10, BrokerOrderType.MarketOnClose)], Token);
            var placed = (await fixture.Broker.PlaceAsync(fixture.Connection, fixture.Account, previews, Token)).Single();

            await engine.TickAsync(Token);
            var working = (await fixture.Broker.GetOrdersAsync(fixture.Connection, fixture.Account, BrokerDateRange.Of(fixture.Today), null, Token)).Items.Single(o => o.OrderId == placed.OrderId);
            fixture.SetTime(new TimeOnly(16, 0));
            await engine.TickAsync(Token);
            var filled = (await fixture.Broker.GetOrdersAsync(fixture.Connection, fixture.Account, BrokerDateRange.Of(fixture.Today), null, Token)).Items.Single(o => o.OrderId == placed.OrderId);

            Assert.Equal(BrokerOrderStatus.Working, working.Status);
            Assert.Equal(BrokerOrderStatus.Filled, filled.Status);
        }

        [Fact]
        public async Task AMarketOnCloseOrderFillsAtTheDaysRealCloseOnceItIsPublished()
        {
            // Founder, December 12: never at a made-up price.  At four the day's close isn't out yet: the order waits, and the
            // close is asked for again five minutes on.
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today) { ClosesPublished = false };
            var history = new MemoryHistory();
            var engine = Engine(fixture, null, history, feed: Feed(eodhd));
            fixture.SetTime(new TimeOnly(15, 0));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);
            fixture.SetPrice("PM-BBB", 61m);   // the made-up price at the close

            fixture.SetTime(new TimeOnly(16, 0));
            await engine.TickAsync(Token);
            var waiting = await OrderAsync(fixture, placed);
            eodhd.ClosesPublished = true;
            fixture.SetTime(new TimeOnly(16, 3));
            await engine.TickAsync(Token);   // too soon to ask again
            var stillWaiting = await OrderAsync(fixture, placed);
            fixture.SetTime(new TimeOnly(16, 5, 1));
            await engine.TickAsync(Token);
            var filled = await OrderAsync(fixture, placed);
            var quote = (await fixture.Broker.GetQuotesAsync(fixture.Connection, ["PM-BBB"], Token)).Single();

            Assert.Equal((BrokerOrderStatus.Working, BrokerOrderStatus.Working), (waiting.Status, stillWaiting.Status));
            Assert.Equal(BrokerOrderStatus.Filled, filled.Status);
            Assert.Equal(55.25m, filled.Executions.Single().Price);
            Assert.Equal((55.25m, BrokerQuoteKind.Close), (quote.Last, quote.Kind));
            Assert.Contains(history.Closes, close => close.SecurityId == "PM-BBB" && close.Day == fixture.Today && close.Close == 55.25m);
        }

        [Fact]
        public async Task ABrokerageDownAtTheCloseSettlesThatDayAtItsRealCloseWhenItNextRuns()
        {
            // December 11: the Brokerage wasn't running at four and settled when it started that evening, at the last close it
            // had kept (the day before's).  Now it settles that day at that day's real close, even days later.
            var fixture = new PlayMoneyFixture();
            var orderDay = fixture.Today;
            fixture.SetTime(new TimeOnly(15, 40));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);
            fixture.SetPrice("PM-BBB", 61m);   // a stale price, the one it would have filled at

            fixture.MoveToTheWeekend();
            var restarted = Engine(fixture, null, new MemoryHistory(), feed: Feed(new MadeUpEodhd(orderDay)));
            await restarted.TickAsync(Token);
            var filled = await OrderAsync(fixture, placed, orderDay);

            Assert.Equal(BrokerOrderStatus.Filled, filled.Status);
            Assert.Equal(55.25m, filled.Executions.Single().Price);
        }

        [Fact]
        public async Task OverTheWeekendTheBrokerageQuotesFridaysRealCloseThoughItHadNoOrders()
        {
            // December 12: down at Friday's close, with nothing to settle, it quoted Thursday's close all weekend.  The last
            // night's close it quotes is the last market day's, taken when it next runs.
            var fixture = new PlayMoneyFixture();
            var friday = new DateOnly(2026, 12, 11);
            var history = new MemoryHistory();
            history.Closes.Add(new DailyCloseRow("PM-BBB", friday.AddDays(-1), 50m));
            fixture.MoveToTheWeekend();   // Saturday, December 12

            await Engine(fixture, null, history, feed: Feed(new MadeUpEodhd(friday))).TickAsync(Token);
            var quote = (await fixture.Broker.GetQuotesAsync(fixture.Connection, ["PM-BBB"], Token)).Single();

            Assert.Equal((55.25m, BrokerQuoteKind.Close), (quote.Last, quote.Kind));
            Assert.Equal(friday, DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(quote.Time, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).DateTime));
            Assert.Contains(history.Closes, close => close.SecurityId == "PM-BBB" && close.Day == friday);
        }

        [Fact]
        public async Task LivePricesAreAskedForOnlyInTheOrderWindowAndOnceAMinute()
        {
            // Founder, December 16: each security asked for is a call of EODHD's daily allowance.  Before 3:30 the close
            // stands; from 3:30 the watched securities are asked for once a minute, not on every tick.
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today);
            var market = new PlayMoneyMarketOptions { Mode = PlayMoneyPriceMode.Live, Seed = 1 };
            var engine = Engine(fixture, null, null, market, Feed(eodhd));
            fixture.SetTime(new TimeOnly(15, 0));
            await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);

            await engine.TickAsync(Token);
            var beforeTheWindow = eodhd.LiveRequests;
            fixture.SetTime(new TimeOnly(15, 30));
            await engine.TickAsync(Token);
            fixture.SetTime(new TimeOnly(15, 30, 30));
            await engine.TickAsync(Token);   // too soon
            var price = fixture.Book.LastPrices().ToDictionary()["PM-BBB"];
            fixture.SetTime(new TimeOnly(15, 31, 1));
            await engine.TickAsync(Token);

            Assert.Equal(0, beforeTheWindow);
            Assert.Equal(2, eodhd.LiveRequests);
            Assert.Equal(57.5m, price);
        }

        [Fact]
        public async Task TheMorningLoadSeedsClosesAndAppliesSplitsAndDividends()
        {
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new TimeOnly(8, 0));
            var history = new MemoryHistory();
            var http = new HttpClient(new MadeUpEodhd(fixture.Today)) { BaseAddress = new Uri("https://eodhd.example/") };
            var feed = new EodhdFeed(http, "not-a-token");
            var market = new PlayMoneyMarketOptions { HistoryDays = 7, Seed = 1 };
            var loader = new PlayMoneyMarketLoader(fixture.Book, feed, history, market, NullLogger<PlayMoneyMarketLoader>.Instance);
            var before = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            await Engine(fixture, loader, history, market).TickAsync(Token);
            var after = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);
            var quote = (await fixture.Broker.GetQuotesAsync(fixture.Connection, ["PM-AAA"], Token)).Single();
            var otc = await fixture.Broker.FindSecuritiesAsync(fixture.Connection, "ZZZ", Token);

            Assert.Equal(60.25m, quote.Last);
            Assert.Equal(BrokerQuoteKind.Close, quote.Kind);
            Assert.Equal(200m, after.Positions.Single(p => p.SecurityId == "PM-AAA").Quantity);
            Assert.Equal(before.Cash + 100m, after.Cash);
            Assert.Empty(otc);
            Assert.Equal(5 * 2, history.Closes.Count);
        }

        [Fact]
        public async Task AMorningLoadThatCantReachEodhdIsTriedAgainAndAppliesItsDividendOnce()
        {
            // Founder, December 11: nothing waits on another service to start.  The dividend's request fails first; nothing is
            // applied, and the load is tried again a minute on.
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new TimeOnly(8, 0));
            var history = new MemoryHistory();
            var eodhd = new MadeUpEodhd(fixture.Today) { FailDividends = 1 };
            var feed = new EodhdFeed(new HttpClient(eodhd) { BaseAddress = new Uri("https://eodhd.example/") }, "not-a-token");
            var market = new PlayMoneyMarketOptions { HistoryDays = 7, Seed = 1 };
            var engine = Engine(fixture, new PlayMoneyMarketLoader(fixture.Book, feed, history, market, NullLogger<PlayMoneyMarketLoader>.Instance), history, market);
            var before = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            await engine.TickAsync(Token);
            var failed = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);
            fixture.SetTime(new TimeOnly(8, 0, 30));
            await engine.TickAsync(Token);   // too soon to try again
            fixture.SetTime(new TimeOnly(8, 1, 5));
            await engine.TickAsync(Token);
            await engine.TickAsync(Token);   // loaded: not again
            var after = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal((before.Cash, 100m), (failed.Cash, failed.Positions.Single(p => p.SecurityId == "PM-AAA").Quantity));
            Assert.Equal(2, eodhd.DividendRequests);
            Assert.Equal((before.Cash + 100m, 200m), (after.Cash, after.Positions.Single(p => p.SecurityId == "PM-AAA").Quantity));
        }

        private static PlayMoneyPriceEngine Engine(PlayMoneyFixture fixture, PlayMoneyMarketLoader? loader, IPlayMoneyHistory? history, PlayMoneyMarketOptions? market = null, EodhdFeed? feed = null)
        {
            var persistence = new PlayMoneyPersistence(fixture.Book, null, new Lifetime(), NullLogger<PlayMoneyPersistence>.Instance);
            return new PlayMoneyPriceEngine(fixture.Book, persistence, fixture.Clock, market ?? new PlayMoneyMarketOptions { Seed = 1 }, new PlayMoneyOptions(), loader, feed, history, NullLogger<PlayMoneyPriceEngine>.Instance);
        }

        private static EodhdFeed Feed(MadeUpEodhd eodhd) => new(new HttpClient(eodhd) { BaseAddress = new Uri("https://eodhd.example/") }, "not-a-token");

        private static async Task<string> BuyAtTheCloseAsync(PlayMoneyFixture fixture, string securityId, decimal quantity)
        {
            var previews = await fixture.Broker.PreviewAsync(fixture.Connection, fixture.Account, [new BrokerOrderRequest("moc", securityId, BrokerSide.Buy, quantity, BrokerOrderType.MarketOnClose)], Token);
            return (await fixture.Broker.PlaceAsync(fixture.Connection, fixture.Account, previews, Token)).Single().OrderId!;
        }

        private static async Task<BrokerOrder> OrderAsync(PlayMoneyFixture fixture, string orderId, DateOnly? day = null) =>
            (await fixture.Broker.GetOrdersAsync(fixture.Connection, fixture.Account, BrokerDateRange.Of(day ?? fixture.Today), null, Token)).Items.Single(o => o.OrderId == orderId);

        private sealed class Lifetime : IHostApplicationLifetime
        {
            public CancellationToken ApplicationStarted => CancellationToken.None;

            public CancellationToken ApplicationStopping => CancellationToken.None;

            public CancellationToken ApplicationStopped => CancellationToken.None;

            public void StopApplication()
            {
            }
        }

        private sealed class MemoryHistory : IPlayMoneyHistory
        {
            public List<DailyCloseRow> Closes { get; } = [];

            public Task<DateOnly?> GetLastDayAsync(CancellationToken cancellationToken) =>
                Task.FromResult(this.Closes.Count == 0 ? (DateOnly?)null : this.Closes.Max(c => c.Day));

            public Task SaveClosesAsync(IEnumerable<DailyCloseRow> closes, CancellationToken cancellationToken)
            {
                this.Closes.AddRange(closes);
                return Task.CompletedTask;
            }

            public Task<IReadOnlyDictionary<string, double>> GetDailyVolatilitiesAsync(DateOnly since, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyDictionary<string, double>>(new Dictionary<string, double>());

            public Task<IReadOnlyDictionary<string, double>> GetDollarVolumesAsync(DateOnly since, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyDictionary<string, double>>(this.Closes
                    .Where(c => c.Day >= since && c.Volume is not null)
                    .GroupBy(c => c.SecurityId)
                    .ToDictionary(g => g.Key, g => g.Average(c => (double)c.Close * c.Volume!.Value)));
        }

        /// <summary>Answers like EODHD, with made-up securities and prices.</summary>
        private sealed class MadeUpEodhd(DateOnly today) : HttpMessageHandler
        {
            /// <summary>Gets or sets how many dividend requests fail before one is answered (EODHD not reachable yet).</summary>
            public int FailDividends { get; set; }

            /// <summary>Gets or sets a value indicating whether a day's closes are out: until they are, EODHD answers with the day before's.</summary>
            public bool ClosesPublished { get; set; } = true;

            /// <summary>Gets how many live price requests were made.</summary>
            public int LiveRequests { get; private set; }

            /// <summary>Gets how many dividend requests were made.</summary>
            public int DividendRequests { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.ToString();
                if (url.Contains("type=dividends", StringComparison.Ordinal) && ++this.DividendRequests <= this.FailDividends)
                {
                    throw new HttpRequestException("EODHD can't be reached.", null, HttpStatusCode.ServiceUnavailable);
                }

                var day = url.Split("date=").ElementAtOrDefault(1)?[..10];
                string json;
                if (url.Contains("real-time/", StringComparison.Ordinal))
                {
                    this.LiveRequests++;
                    json = """[{"code":"PM-AAA.US","close":101},{"code":"PM-BBB.US","close":57.5}]""";
                }
                else if (url.Contains("type=common_stock", StringComparison.Ordinal))
                {
                    json = """[{"Code":"PM-AAA","Name":"Alpha","Exchange":"NYSE","Currency":"USD","Type":"Common Stock"},{"Code":"PM-BBB","Name":"Beta","Exchange":"NASDAQ","Currency":"USD","Type":"Common Stock"},{"Code":"ZZZ","Name":"Over the counter","Exchange":"OTC","Currency":"USD","Type":"Common Stock"}]""";
                }
                else if (url.Contains("type=etf", StringComparison.Ordinal))
                {
                    json = "[]";
                }
                else if (url.Contains("type=splits", StringComparison.Ordinal))
                {
                    json = $$"""[{"code":"PM-AAA","date":"{{today:yyyy-MM-dd}}","split":"2.000000/1.000000"}]""";
                }
                else if (url.Contains("type=dividends", StringComparison.Ordinal))
                {
                    json = $$"""[{"code":"PM-AAA","date":"{{today:yyyy-MM-dd}}","dividend":"0.50"}]""";
                }
                else
                {
                    day = this.ClosesPublished ? day : DateOnly.Parse(day!, System.Globalization.CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    json = $$"""[{"code":"PM-AAA","date":"{{day}}","close":120.5,"volume":5000000},{"code":"PM-BBB","date":"{{day}}","close":"55.25"},{"code":"ZZZ","date":"{{day}}","close":1}]""";
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
            }
        }
    }
}
