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

    /// <summary>The Brokerage's day: the morning load, prices read only in the day, and the close settled once they stop.</summary>
    public sealed class PlayMoneyDayTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task TheMarketsPricesAreReadOnceAMinuteFromNineFortySixToFourFifteen()
        {
            // Founder, December 20: from 9:46, when the sixteen-minute-old prices are the open's: 390 requests, 100 calls each.
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today) { Clock = fixture.Clock };
            var engine = Engine(fixture, null, null, feed: Feed(eodhd));
            for (var time = new TimeOnly(9, 0); time < new TimeOnly(17, 0); time = time.Add(TimeSpan.FromSeconds(20)))
            {
                fixture.SetTime(time);
                await engine.TickAsync(Token);
            }

            Assert.Equal(390, eodhd.PriceRequests.Count);
            Assert.Equal((new TimeOnly(9, 46), new TimeOnly(16, 15)), (eodhd.PriceRequests[0], eodhd.PriceRequests[^1]));
        }

        [Fact]
        public async Task NoPricesAreReadOutsideTheDayOnAnEarlyCloseOrAHoliday()
        {
            // Founder, December 24: EODHD is never polled outside trading hours (sixteen minutes behind, as its prices are).
            var day = new DateOnly(2026, 12, 8);
            async Task<List<TimeOnly>> RequestsAsync(PlayMoneyOptions options)
            {
                var fixture = new PlayMoneyFixture(options);
                var eodhd = new MadeUpEodhd(fixture.Today) { Clock = fixture.Clock };
                var engine = Engine(fixture, null, null, feed: Feed(eodhd));
                for (var minute = 0; minute < 24 * 60; minute++)
                {
                    fixture.SetTime(TimeOnly.MinValue.AddMinutes(minute));
                    await engine.TickAsync(Token);
                }

                return eodhd.PriceRequests;
            }

            var early = await RequestsAsync(new PlayMoneyOptions { EarlyCloses = [day] });
            Assert.Equal(210, early.Count);
            Assert.Equal((new TimeOnly(9, 46), new TimeOnly(13, 15)), (early[0], early[^1]));
            Assert.Empty(await RequestsAsync(new PlayMoneyOptions { Holidays = [day] }));
        }

        [Fact]
        public async Task ADelayedPriceIsShownWithTheMarketsOwnTime()
        {
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new TimeOnly(15, 0));
            await Engine(fixture, null, null, feed: Feed(new MadeUpEodhd(fixture.Today) { Clock = fixture.Clock })).TickAsync(Token);

            var quote = (await fixture.Broker.GetQuotesAsync(fixture.Connection, ["PM-BBB"], Token)).Single();

            Assert.Equal((57.5m, BrokerQuoteKind.Delayed, fixture.Clock.GetUtcNow().AddMinutes(-15)), (quote.Last, quote.Kind, quote.Time));
        }

        [Fact]
        public async Task NothingIsReadOnAWeekendOrWhenItIsSwitchedOff()
        {
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today) { Clock = fixture.Clock };
            await Engine(fixture, null, null, new PlayMoneyMarketOptions { ReadDelayedPrices = false }, Feed(eodhd)).TickAsync(Token);
            fixture.MoveToTheWeekend();
            await Engine(fixture, null, null, feed: Feed(eodhd)).TickAsync(Token);

            Assert.Empty(eodhd.PriceRequests);
        }

        [Fact]
        public async Task AFailedReadingIsNotTriedAgainUntilTheNextMinute()
        {
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today) { Clock = fixture.Clock, FailPrices = true };
            var engine = Engine(fixture, null, null, feed: Feed(eodhd));
            fixture.SetTime(new TimeOnly(11, 0));
            await Assert.ThrowsAsync<HttpRequestException>(() => engine.TickAsync(Token));
            fixture.SetTime(new TimeOnly(11, 0, 30));
            await engine.TickAsync(Token);
            eodhd.FailPrices = false;
            fixture.SetTime(new TimeOnly(11, 1));
            await engine.TickAsync(Token);

            Assert.Equal(2, eodhd.PriceRequests.Count);
            Assert.Equal(57.5m, fixture.Book.LastPrices().ToDictionary()["PM-BBB"]);
        }

        [Fact]
        public async Task WithNoFeedOrdersFillAtTheLastPriceAtTheSettlement()
        {
            var fixture = new PlayMoneyFixture();
            var engine = Engine(fixture, null, null);
            fixture.SetTime(new TimeOnly(15, 0));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);

            fixture.SetTime(new TimeOnly(16, 59));
            await engine.TickAsync(Token);
            var working = await OrderAsync(fixture, placed);
            fixture.SetTime(new TimeOnly(17, 0));
            await engine.TickAsync(Token);
            var filled = await OrderAsync(fixture, placed);

            Assert.Equal((BrokerOrderStatus.Working, BrokerOrderStatus.Filled), (working.Status, filled.Status));
        }

        [Fact]
        public async Task ATradeSettlesToTheCentWhenTheCloseHasMoreDecimals()
        {
            // December 18: 202 AAPL at 337.932 is 68,262.264.  The ledger posts 68,262.26, so the Brokerage must too.
            var fixture = new PlayMoneyFixture();
            var before = (await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash;
            fixture.SetPrice("PM-BBB", 7.932m);
            await BuyAtTheCloseAsync(fixture, "PM-BBB", 202);
            fixture.CloseTheDay();

            Assert.Equal(before - 1_602.26m, (await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash);
        }

        [Fact]
        public async Task TheOfficialCloseIsNotAskedForUntilTheSettlement()
        {
            // Founder, December 16: EODHD can publish the close minutes after four, before orders end at 4:05.  And it revises
            // it for the closing auction (December 18: AAPL 337.932 at 4:16 and 4:30, 337.76 at 5:00), so it is read at 5:00.
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today) { Clock = fixture.Clock };
            var history = new MemoryHistory();
            history.Closes.Add(new DailyCloseRow("PM-BBB", fixture.Today.AddDays(-1), 50m));
            var engine = Engine(fixture, null, history, feed: Feed(eodhd));
            fixture.SetTime(new TimeOnly(16, 4));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);
            foreach (var time in new[] { new TimeOnly(16, 4), new TimeOnly(16, 5), new TimeOnly(16, 15), new TimeOnly(16, 16), new TimeOnly(16, 59) })
            {
                fixture.SetTime(time);
                await engine.TickAsync(Token);
            }

            var asked = eodhd.CloseRequests;
            var shown = fixture.Book.LastPrices().ToDictionary()["PM-BBB"];
            fixture.SetTime(new TimeOnly(17, 0));
            await engine.TickAsync(Token);

            Assert.Equal((0, 57.5m), (asked, shown));
            Assert.Equal(55.25m, (await OrderAsync(fixture, placed)).Executions.Single().Price);
        }

        [Fact]
        public async Task AnOrderWhoseCloseIsMissingWaitsForItAndExpiresOnTheNextMarketMorning()
        {
            var fixture = new PlayMoneyFixture();
            var day = fixture.Today;
            var eodhd = new MadeUpEodhd(day) { Missing = "PM-BBB" };
            var engine = Engine(fixture, null, null, feed: Feed(eodhd));
            fixture.SetTime(new TimeOnly(15, 0));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);

            fixture.SetTime(new TimeOnly(17, 0));
            await engine.TickAsync(Token);
            fixture.SetTime(new TimeOnly(17, 5, 1));
            await engine.TickAsync(Token);
            var waiting = await OrderAsync(fixture, placed);
            var asked = eodhd.CloseRequests;
            fixture.Clock.Set(day.AddDays(1), new TimeOnly(7, 59, 59));
            await engine.TickAsync(Token);
            var stillWaiting = await OrderAsync(fixture, placed, day);
            fixture.Clock.Set(day.AddDays(1), new TimeOnly(8, 29, 59));
            await engine.TickAsync(Token);
            var expired = await OrderAsync(fixture, placed, day);

            Assert.Equal((BrokerOrderStatus.Working, 2, BrokerOrderStatus.Working), (waiting.Status, asked, stillWaiting.Status));
            Assert.Equal(BrokerOrderStatus.Expired, expired.Status);
            Assert.Contains("no official close", expired.Reason, StringComparison.Ordinal);
        }

        [Fact]
        public async Task AMarketOnCloseOrderFillsAtTheDaysRealCloseOnceItIsPublished()
        {
            // Founder, December 12: never at a price read in the day.  At 5:00 the day's close isn't out yet: the order waits, and
            // the close is asked for again five minutes on.
            var fixture = new PlayMoneyFixture();
            var eodhd = new MadeUpEodhd(fixture.Today) { ClosesPublished = false };
            var history = new MemoryHistory();
            var engine = Engine(fixture, null, history, feed: Feed(eodhd));
            fixture.SetTime(new TimeOnly(15, 0));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);
            fixture.SetPrice("PM-BBB", 61m);   // the last delayed price

            fixture.SetTime(new TimeOnly(17, 0));
            await engine.TickAsync(Token);
            var waiting = await OrderAsync(fixture, placed);
            eodhd.ClosesPublished = true;
            fixture.SetTime(new TimeOnly(17, 3));
            await engine.TickAsync(Token);   // too soon to ask again
            var stillWaiting = await OrderAsync(fixture, placed);
            fixture.SetTime(new TimeOnly(17, 5, 1));
            await engine.TickAsync(Token);
            var filled = await OrderAsync(fixture, placed);
            var quote = (await fixture.Broker.GetQuotesAsync(fixture.Connection, ["PM-BBB"], Token)).Single();

            Assert.Equal((BrokerOrderStatus.Working, BrokerOrderStatus.Working), (waiting.Status, stillWaiting.Status));
            Assert.Equal(BrokerOrderStatus.Filled, filled.Status);
            Assert.Equal(55.25m, filled.Executions.Single().Price);
            Assert.Equal((55.25m, BrokerQuoteKind.Close), (quote.Last, quote.Kind));
            Assert.Contains(history.Closes, close => close.SecurityId == "PM-BBB" && close.Day == fixture.Today && close.Close == 55.25m);
        }

        [Theory]
        [InlineData(8, 9, 1)] // Tuesday's close at one in the morning
        [InlineData(11, 14, 7)] // Friday's, on Monday morning
        public async Task ACloseThatComesAfterMidnightFillsTheDaysOrdersAsThatDaysTrades(int orderDay, int closeDay, int hour)
        {
            // December 24, an early close: by 3:49 pm EODHD had published 24 closes of some 7,700, and 259 orders waited.
            var fixture = new PlayMoneyFixture(new PlayMoneyOptions());
            var day = new DateOnly(2026, 12, orderDay);
            fixture.Clock.Set(day, new TimeOnly(15, 0));
            var eodhd = new MadeUpEodhd(day) { Missing = "PM-BBB" };
            var engine = Engine(fixture, null, null, feed: Feed(eodhd));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);
            fixture.SetTime(new TimeOnly(17, 0));
            await engine.TickAsync(Token);

            eodhd.Missing = null;
            fixture.Clock.Set(new DateOnly(2026, 12, closeDay), new TimeOnly(hour, 0));
            await engine.TickAsync(Token);
            var filled = await OrderAsync(fixture, placed, day);
            var trade = (await fixture.Broker.GetTransactionsAsync(fixture.Connection, fixture.Account, BrokerDateRange.Of(day), null, Token)).Items.Single(t => t.OrderId == placed);

            Assert.Equal((BrokerOrderStatus.Filled, 55.25m), (filled.Status, filled.Executions.Single().Price));
            Assert.Equal(day.ToDateTime(new TimeOnly(17, 0)), TimeZoneInfo.ConvertTime(filled.Executions.Single().Time, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).DateTime);
            Assert.Equal((day, -552.50m), (trade.TradeDate, trade.Amount));
        }

        [Fact]
        public async Task OnceTheDayIsPastItsClosesAreAskedForEveryHalfHourUntilTheNextMarketMorning()
        {
            var fixture = new PlayMoneyFixture();
            var day = fixture.Today;
            var eodhd = new MadeUpEodhd(day) { ClosesPublished = false };
            var engine = Engine(fixture, null, null, feed: Feed(eodhd));
            fixture.SetTime(new TimeOnly(15, 0));
            var placed = await BuyAtTheCloseAsync(fixture, "PM-BBB", 10);
            for (var minute = 0; minute < 8 * 60; minute++)
            {
                fixture.Clock.Set(day.AddDays(1), TimeOnly.MinValue.AddMinutes(minute));
                await engine.TickAsync(Token);
            }

            var asked = eodhd.CloseRequests;
            fixture.SetTime(new TimeOnly(8, 0));
            await engine.TickAsync(Token);

            Assert.Equal(16, asked);
            Assert.Equal(BrokerOrderStatus.Expired, (await OrderAsync(fixture, placed, day)).Status);   // EODHD answers, with no close at all for the day
        }

        [Fact]
        public async Task TheMorningLoadWaitsForTheLastDaysOrdersToSettle()
        {
            // The day's two-for-one split and dividend are for the shares held at the last close: a trade settled late is still
            // made before them, or its ten old shares would never be split.
            var fixture = new PlayMoneyFixture();
            var day = fixture.Today;
            var eodhd = new MadeUpEodhd(day.AddDays(1)) { Missing = "PM-AAA" };
            var history = new MemoryHistory();
            var market = new PlayMoneyMarketOptions { HistoryDays = 7, LoadTime = new TimeOnly(7, 0) };
            var loader = new PlayMoneyMarketLoader(fixture.Book, Feed(eodhd), history, market, NullLogger<PlayMoneyMarketLoader>.Instance);
            fixture.SetTime(new TimeOnly(15, 0));
            await BuyAtTheCloseAsync(fixture, "PM-AAA", 10);
            fixture.Clock.Set(day.AddDays(1), new TimeOnly(7, 0));
            var engine = Engine(fixture, loader, history, market, Feed(eodhd));
            await engine.TickAsync(Token);
            var waiting = eodhd.DividendRequests;
            eodhd.Missing = null;
            fixture.SetTime(new TimeOnly(7, 30));
            await engine.TickAsync(Token);

            Assert.Equal((0, 1), (waiting, eodhd.DividendRequests));
            Assert.Equal(220m, (await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Positions.Single(p => p.SecurityId == "PM-AAA").Quantity);
        }

        [Fact]
        public async Task ARestartTheSameDayAppliesNoDividendOrSplitAgain()
        {
            // December 24: restarted at 11:49, the Brokerage paid the 8:00 dividend a second time.
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new TimeOnly(8, 0));
            var history = new MemoryHistory();
            var market = new PlayMoneyMarketOptions { HistoryDays = 7 };
            PlayMoneyPriceEngine Start() => Engine(fixture, new PlayMoneyMarketLoader(fixture.Book, Feed(new MadeUpEodhd(fixture.Today)), history, market, NullLogger<PlayMoneyMarketLoader>.Instance), history, market);

            var opening = (await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash;
            await Start().TickAsync(Token);
            var before = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);
            fixture.SetTime(new TimeOnly(11, 49));
            await Start().TickAsync(Token);   // a new engine doesn't remember the load; the books do
            var after = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal(opening + 100m, before.Cash);
            Assert.Equal((before.Cash, 200m), (after.Cash, after.Positions.Single(p => p.SecurityId == "PM-AAA").Quantity));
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
        public async Task TheMorningLoadSeedsClosesAndAppliesSplitsAndDividends()
        {
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new TimeOnly(8, 0));
            var history = new MemoryHistory();
            var http = new HttpClient(new MadeUpEodhd(fixture.Today)) { BaseAddress = new Uri("https://eodhd.example/") };
            var feed = new EodhdFeed(http, "not-a-token");
            var market = new PlayMoneyMarketOptions { HistoryDays = 7 };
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
        public async Task ASecurityListedSinceTheLastLoadGetsTheLastClose()
        {
            // December 17: NYSE Arca was added after the morning load, and the Brokerage restarted.  Every day's closes were
            // already read, so its funds had no price, and no order could be sized for them until the first delayed price.
            var fixture = new PlayMoneyFixture();
            fixture.SetTime(new TimeOnly(8, 0));
            var yesterday = fixture.Today.AddDays(-1);
            while (!fixture.Book.IsTradingDay(yesterday))
            {
                yesterday = yesterday.AddDays(-1);
            }

            var history = new MemoryHistory();
            history.Closes.Add(new DailyCloseRow("PM-AAA", yesterday, 120.5m));
            var eodhd = new MadeUpEodhd(fixture.Today) { ListsFund = true };
            var market = new PlayMoneyMarketOptions { HistoryDays = 7 };
            var loader = new PlayMoneyMarketLoader(fixture.Book, Feed(eodhd), history, market, NullLogger<PlayMoneyMarketLoader>.Instance);

            await Engine(fixture, loader, history, market).TickAsync(Token);
            var quote = (await fixture.Broker.GetQuotesAsync(fixture.Connection, ["PM-ETF"], Token)).Single();

            Assert.Equal((40.5m, BrokerQuoteKind.Close), (quote.Last, quote.Kind));
            Assert.Equal(1, eodhd.CloseRequests);
            Assert.Contains(history.Closes, close => close.SecurityId == "PM-ETF" && close.Day == yesterday);
            Assert.DoesNotContain(history.Closes, close => close.SecurityId == "PM-BBB" && close.Day == yesterday);   // priced already: not read for it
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
            var market = new PlayMoneyMarketOptions { HistoryDays = 7 };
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
            return new PlayMoneyPriceEngine(fixture.Book, persistence, fixture.Clock, market ?? new PlayMoneyMarketOptions(), loader, feed, history, NullLogger<PlayMoneyPriceEngine>.Instance);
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
        }

        /// <summary>Answers like EODHD, with made-up securities and prices.</summary>
        private sealed class MadeUpEodhd(DateOnly today) : HttpMessageHandler
        {
            /// <summary>Gets or sets how many dividend requests fail before one is answered (EODHD not reachable yet).</summary>
            public int FailDividends { get; set; }

            /// <summary>Gets or sets a value indicating whether a day's closes are out: until they are, EODHD answers with the day before's.</summary>
            public bool ClosesPublished { get; set; } = true;

            /// <summary>Gets or sets the clock its delayed prices are fifteen minutes behind.</summary>
            public TimeProvider? Clock { get; set; }

            /// <summary>Gets or sets a value indicating whether price requests are refused (the day's calls are used up).</summary>
            public bool FailPrices { get; set; }

            /// <summary>Gets or sets a value indicating whether a fund on NYSE Arca, PM-ETF, is listed and has closes.</summary>
            public bool ListsFund { get; set; }

            /// <summary>Gets or sets a security whose close is never published.</summary>
            public string? Missing { get; set; }

            /// <summary>Gets when each request for the market's prices was made, in New York.</summary>
            public List<TimeOnly> PriceRequests { get; } = [];

            /// <summary>Gets how many requests for a day's closes were made.</summary>
            public int CloseRequests { get; private set; }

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
                    Assert.Contains("ex=US", url, StringComparison.Ordinal);
                    var now = (this.Clock ?? TimeProvider.System).GetUtcNow();
                    this.PriceRequests.Add(TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).DateTime));
                    if (this.FailPrices)
                    {
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.PaymentRequired));
                    }

                    var asOf = now.AddMinutes(-15).ToUnixTimeSeconds();
                    json = $$"""[{"code":"PM-AAA.US","timestamp":{{asOf}},"close":101},{"code":"PM-BBB.US","timestamp":{{asOf - 60}},"close":57.5},{"code":"ZZZ.US","timestamp":"NA","close":"NA"}]""";
                }
                else if (url.Contains("type=common_stock", StringComparison.Ordinal))
                {
                    json = """[{"Code":"PM-AAA","Name":"Alpha","Exchange":"NYSE","Currency":"USD","Type":"Common Stock"},{"Code":"PM-BBB","Name":"Beta","Exchange":"NASDAQ","Currency":"USD","Type":"Common Stock"},{"Code":"ZZZ","Name":"Over the counter","Exchange":"OTC","Currency":"USD","Type":"Common Stock"}]""";
                }
                else if (url.Contains("type=etf", StringComparison.Ordinal))
                {
                    json = this.ListsFund ? """[{"Code":"PM-ETF","Name":"Fund","Exchange":"NYSE ARCA","Currency":"USD","Type":"ETF"}]""" : "[]";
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
                    this.CloseRequests++;
                    day = this.ClosesPublished ? day : DateOnly.Parse(day!, System.Globalization.CultureInfo.InvariantCulture).AddDays(-1).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                    json = $$"""[{"code":"PM-AAA","date":"{{day}}","close":120.5,"volume":5000000},{"code":"PM-BBB","date":"{{day}}","close":"55.25"},{"code":"ZZZ","date":"{{day}}","close":1}]""";
                    json = this.ListsFund ? json.Replace("]", $$""",{"code":"PM-ETF","date":"{{day}}","close":40.5}]""", StringComparison.Ordinal) : json;
                    json = this.Missing is { } missing ? json.Replace(missing, "NONE", StringComparison.Ordinal) : json;
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
            }
        }
    }
}
