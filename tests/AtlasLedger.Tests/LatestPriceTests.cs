// <copyright file="LatestPriceTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.TestData;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Holdings;
    using server::AtlasLedger.Server.Market;
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// One latest price (founder, December 12): the ledger values at the latest price it has, whatever its time (on a weekend,
    /// after a restart, last night's close), and trades only on a quote from the current market day.
    /// </summary>
    public sealed class LatestPriceTests
    {
        private static readonly string[] Allocating =
        [
            "--Services:StartOn=rules",
        ];

        private static readonly DateOnly Saturday = NextSaturday();

        [Fact]
        public void TheCurrentMarketDayOnAWeekendIsFriday()
        {
            Assert.Equal(new DateOnly(2026, 12, 11), TradingWindow.MarketDayOf(new DateOnly(2026, 12, 12)));
            Assert.Equal(new DateOnly(2026, 12, 11), TradingWindow.MarketDayOf(new DateOnly(2026, 12, 13)));
            Assert.Equal(new DateOnly(2026, 12, 14), TradingWindow.MarketDayOf(new DateOnly(2026, 12, 14)));
            Assert.Equal(new DateOnly(2026, 12, 24), TradingWindow.MarketDayOf(new DateOnly(2026, 12, 25)));
        }

        [Fact]
        public void AHoldingPricedAtLastNightsCloseIsPricedButStaleOnlyOnTheNextMarketDay()
        {
            var accountId = Guid.NewGuid();
            var assetId = Guid.NewGuid();
            PoolMember[] members = [new(Guid.NewGuid(), Guid.NewGuid(), accountId, IsTradable: true)];
            PositionState[] positions = [new(accountId, assetId, AssetType.Equity, "USD", 1m, 1m, 10m, null, false, DateTimeOffset.UnixEpoch, 1)];
            var friday = new DateOnly(2026, 12, 11);
            EffectivePrice[] prices = [new(assetId, 100m, "USD", MarketCalendar.CloseTime(friday), PriceSource.Market)];

            Assert.Empty(PoolValueRule.WaitingOf("USD", members, positions, prices));
            Assert.Empty(PoolValueRule.StaleOf("USD", members, positions, prices, Closed(friday)));
            Assert.Empty(PoolValueRule.StaleOf("USD", members, positions, prices, Closed(new DateOnly(2026, 12, 12))));
            Assert.Equal([assetId], PoolValueRule.StaleOf("USD", members, positions, prices, Closed(new DateOnly(2026, 12, 14))));

            // No price at all: waiting, whatever the day.
            Assert.Equal([assetId], PoolValueRule.WaitingOf("USD", members, positions, []));
        }

        [Fact]
        public void WhileTheWindowIsOpenAQuoteThatHasGoneStaleIsNotTradedOn()
        {
            // Founder, December 16: the feed stopped at noon; the run at 3:55 must not size orders from its prices.
            var day = new DateOnly(2026, 12, 14);
            var run = MarketCalendar.CloseTime(day).AddMinutes(-5);
            var accountId = Guid.NewGuid();
            var assetId = Guid.NewGuid();
            PoolMember[] members = [new(Guid.NewGuid(), Guid.NewGuid(), accountId, IsTradable: true)];
            PositionState[] positions = [new(accountId, assetId, AssetType.Equity, "USD", 1m, 1m, 10m, null, false, DateTimeOffset.UnixEpoch, 1)];
            var open = new TradingWindowFact(day, run, IsOpen: true);

            Assert.Equal([assetId], PoolValueRule.StaleOf("USD", members, positions, [PricedAt(MarketCalendar.CloseTime(day).AddHours(-4))], open));
            Assert.Empty(PoolValueRule.StaleOf("USD", members, positions, [PricedAt(run.AddMinutes(-15))], open));   // delayed, as it should be
            Assert.Empty(PoolValueRule.StaleOf("USD", members, positions, [PricedAt(MarketCalendar.CloseTime(day).AddHours(-4))], Closed(day)));

            EffectivePrice PricedAt(DateTimeOffset time) => new(assetId, 100m, "USD", time, PriceSource.Market);
        }

        [Fact]
        public async Task OnAWeekendThePortfolioIsValuedAndBalancedAtFridaysClose()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var noon = At(Saturday, 12);
            var (server, tool, tenantId) = await StartAsync(noon, MarketCalendar.CloseTime(MarketCalendar.PreviousMarketDay(Saturday)), cancellationToken);
            await using (server)
            {
                // Valued at Friday's close, the pool balances: two buys, each a balanced pair, and nothing waits.
                var found = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 2);
                Assert.Empty(found.Orders);
                var holdings = await tool.GetHoldingsAsync(tenantId, cancellationToken);
                Assert.False(holdings.Accounts.Single().IsWaiting);
            }
        }

        [Fact]
        public async Task OnAMarketDayBeforeItsFirstQuoteThePortfolioIsValuedButNothingIsAllocated()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var monday = Saturday.AddDays(1);
            while (!MarketCalendar.IsMarketDay(monday))
            {
                monday = monday.AddDays(1);
            }

            var (server, tool, tenantId) = await StartAsync(At(monday, 10), MarketCalendar.CloseTime(MarketCalendar.PreviousMarketDay(monday)), cancellationToken);
            await using (server)
            {
                // Last night's close values the account, so nothing waits; but nothing is allocated until a quote from today.
                var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => !found.Holdings.Any(holding => holding.AssetType == AssetType.Equity) && found.Accounts.Count == 1);
                Assert.False(holdings.Accounts.Single().IsWaiting);
                await Task.Delay(1_500, cancellationToken);
                Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);
            }
        }

        [Fact]
        public async Task TheMarketHistoryNeverSetsALatestPrice()
        {
            // Founder, December 12: the latest price is the broker's alone; the vendor's history is for statistics, fundamentals and
            // back-tests.  On December 11 the history replaced the Play Money broker's price with the vendor's close every night.
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With([], services => services.AddSingleton<IMarketHistorySource>(new Vendor()));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState()), cancellationToken);
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            var quoted = DateTimeOffset.UtcNow.AddDays(-3);
            partition.PublishPrice(new server::AtlasLedger.Model.Primary.Price { Scheme = SymbolScheme.Ticker, Code = "AAA", Currency = CurrencyCode.UnitedStatesDollar, Last = 123.45m, AsOf = quoted });

            await tool.SetServiceAsync("market-history", isOn: true, cancellationToken: cancellationToken);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            var lastClose = MarketCalendar.PreviousMarketDay(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MarketCalendar.Zone).DateTime));
            while (partition.FindClosingPrice(SymbolScheme.Ticker, "BBB", CurrencyCode.UnitedStatesDollar, lastClose) is null)
            {
                Assert.True(DateTimeOffset.UtcNow < deadline, "The history never loaded BBB's closes.");
                await Task.Delay(100, cancellationToken);
            }

            // BBB has its history and no price; AAA's broker price stands, though older than the closes.
            var aaa = partition.FindPrice(SymbolScheme.Ticker, "AAA", CurrencyCode.UnitedStatesDollar)!;
            Assert.Null(partition.FindPrice(SymbolScheme.Ticker, "BBB", CurrencyCode.UnitedStatesDollar));
            Assert.Equal((123.45m, quoted), (aaa.Last, aaa.AsOf));
        }

        private static async Task<(ServerFixture Server, LedgerApiClient Tool, Guid TenantId)> StartAsync(DateTimeOffset now, DateTimeOffset pricedAt, CancellationToken cancellationToken)
        {
            var server = ServerFixture.With(Allocating, services => services.AddSingleton<TimeProvider>(new Clock(now)));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            foreach (var ticker in new[] { "AAA", "BBB" })
            {
                partition.PublishPrice(new server::AtlasLedger.Model.Primary.Price { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = CurrencyCode.UnitedStatesDollar, Last = 100m, AsOf = pricedAt });
            }

            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            return (server, tool, tenantId);
        }

        private static TradingWindowFact Closed(DateOnly day) => new(day, At(day, 12), IsOpen: false);

        private static DateTimeOffset At(DateOnly day, int hour)
        {
            var local = day.ToDateTime(new TimeOnly(hour, 0));
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
        }

        private static DateOnly NextSaturday()
        {
            var day = TradingWindow.DayOf(DateTimeOffset.UtcNow).AddDays(1);
            while (day.DayOfWeek != DayOfWeek.Saturday || !MarketCalendar.IsMarketDay(day.AddDays(-1)))
            {
                day = day.AddDays(1);
            }

            return day;
        }

        /// <summary>The clock moved to a moment, running on from it.</summary>
        private sealed class Clock(DateTimeOffset now) : TimeProvider
        {
            private readonly TimeSpan offset = now - DateTimeOffset.UtcNow;

            public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + this.offset;
        }

        /// <summary>A vendor with every weekday's close, and no dividends or splits.</summary>
        private sealed class Vendor : IMarketHistorySource
        {
            public Task<IReadOnlyList<DailyClose>> GetClosesAsync(string ticker, DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<DailyClose>>(Enumerable.Range(0, through.DayNumber - from.DayNumber + 1)
                    .Select(from.AddDays)
                    .Where(MarketCalendar.IsMarketDay)
                    .Select(day => new DailyClose(day, 400m + (day.DayNumber % 30)))
                    .ToArray());

            public Task<IReadOnlyList<CashDividend>> GetDividendsAsync(string ticker, DateOnly from, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<CashDividend>>([]);

            public Task<IReadOnlyList<StockSplit>> GetSplitsAsync(string ticker, DateOnly from, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<StockSplit>>([]);

            public Task<IReadOnlyList<DailyRate>> GetRatesAsync(string code, DateOnly from, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<DailyRate>>([new DailyRate(from, 0.04m)]);
        }
    }
}
