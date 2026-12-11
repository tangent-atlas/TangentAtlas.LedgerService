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

        private static PlayMoneyPriceEngine Engine(PlayMoneyFixture fixture, PlayMoneyMarketLoader? loader, IPlayMoneyHistory? history, PlayMoneyMarketOptions? market = null)
        {
            var persistence = new PlayMoneyPersistence(fixture.Book, null, new Lifetime(), NullLogger<PlayMoneyPersistence>.Instance);
            return new PlayMoneyPriceEngine(fixture.Book, persistence, fixture.Clock, market ?? new PlayMoneyMarketOptions { Seed = 1 }, new PlayMoneyOptions(), loader, null, history, NullLogger<PlayMoneyPriceEngine>.Instance);
        }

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
        }

        /// <summary>Answers like EODHD, with made-up securities and prices.</summary>
        private sealed class MadeUpEodhd(DateOnly today) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var url = request.RequestUri!.ToString();
                var day = url.Split("date=").ElementAtOrDefault(1)?[..10];
                string json;
                if (url.Contains("type=common_stock", StringComparison.Ordinal))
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
                    json = $$"""[{"code":"PM-AAA","date":"{{day}}","close":120.5},{"code":"PM-BBB","date":"{{day}}","close":"55.25"},{"code":"ZZZ","date":"{{day}}","close":1}]""";
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
            }
        }
    }
}
