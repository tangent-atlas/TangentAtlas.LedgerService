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
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Holdings;
    using server::AtlasLedger.Server.Market;
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// One latest price (founder, December 12): the ledger values at the latest price it has, whatever its time (on a weekend,
    /// after a restart, last night's close), and figures shares from it, and trades on it, all the same.  Prices
    /// that have fallen behind the market are one alert (founder, December 24).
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
        public void APriceIsStaleHalfAnHourBehindTheMarketAndNeverWhileTheMarketStandsStill()
        {
            var friday = new DateOnly(2026, 12, 11);
            var monday = new DateOnly(2026, 12, 14);
            var fridaysClose = MarketCalendar.CloseTime(friday);

            // Through the weekend and until half an hour after Monday's open, Friday's last half hour is current.
            Assert.All(
                new[] { At(friday, 17), At(friday.AddDays(1), 12), At(monday, 9), At(monday, 9).AddMinutes(59) },
                now => Assert.Equal(fridaysClose.AddMinutes(-30), TradingWindow.PricesSince(now)));

            // Then it follows the market, in steps of five minutes, and stops at the close.
            Assert.Equal(At(monday, 9).AddMinutes(30), TradingWindow.PricesSince(At(monday, 10)));
            Assert.Equal(At(monday, 9).AddMinutes(30), TradingWindow.PricesSince(At(monday, 10).AddMinutes(4)));
            Assert.Equal(At(monday, 15).AddMinutes(25), TradingWindow.PricesSince(At(monday, 15).AddMinutes(56)));
            Assert.Equal(At(monday, 15).AddMinutes(30), TradingWindow.PricesSince(At(monday, 16).AddMinutes(5)));

            // An early close (the day before Christmas), and Christmas.
            Assert.Equal(At(new DateOnly(2026, 12, 24), 12).AddMinutes(30), TradingWindow.PricesSince(At(new DateOnly(2026, 12, 24), 15)));
            Assert.Equal(At(new DateOnly(2026, 12, 24), 12).AddMinutes(30), TradingWindow.PricesSince(At(new DateOnly(2026, 12, 25), 12)));
        }

        [Fact]
        public void OnlyThePricesSharesAreFiguredFromCanBeStale()
        {
            var since = At(new DateOnly(2026, 12, 14), 12);
            var (portfolioId, accountId, held, targeted) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            TradingAccount[] tradings = [new(portfolioId, "USD", accountId, Guid.NewGuid())];
            PoolMember[] members = [new(portfolioId, Guid.NewGuid(), accountId, IsTradable: true)];
            PositionState[] positions = [new(accountId, held, AssetType.Equity, "USD", 1m, 1m, 10m, null, false, DateTimeOffset.UnixEpoch, 1)];
            TargetSet[] targets = [new(portfolioId, "USD", [new TargetWeight(portfolioId, targeted, "USD", 0.5m, 0.005m, false)])];

            Assert.False(Stale(Priced(held, 0), Priced(targeted, 0)));
            Assert.True(Stale(Priced(held, 1), Priced(targeted, 0)));
            Assert.True(Stale(Priced(held, 0), Priced(targeted, 1)));
            Assert.False(Stale(Priced(held, 0), Priced(Guid.NewGuid(), 1)));   // followed, neither held nor targeted

            // No price at all isn't an old one: the currency waits.
            Assert.False(Stale());
            Assert.Equal([held], PoolValueRule.WaitingOf("USD", members, positions, []));
            Assert.Empty(PoolValueRule.WaitingOf("USD", members, positions, [Priced(held, 600)]));

            bool Stale(params EffectivePrice[] prices) => StalePricesBreachRule.IsStale(since, tradings, members, positions, targets, prices);
            EffectivePrice Priced(Guid assetId, int minutesTooOld) => new(assetId, 100m, "USD", since.AddMinutes(-minutesTooOld), PriceSource.Market);
        }

        [Fact]
        public async Task OnAWeekendThePortfolioIsValuedAndBalancedAtFridaysClose()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var noon = At(Saturday, 12);
            var (server, tool, tenantId) = await StartAsync(Allocating, noon, MarketCalendar.CloseTime(MarketCalendar.PreviousMarketDay(Saturday)), cancellationToken);
            await using (server)
            {
                // Valued at Friday's close, the pool balances: two buys, each a balanced pair, and nothing waits.
                var found = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 2);
                Assert.Empty(found.Orders);
                var holdings = await tool.GetHoldingsAsync(tenantId, cancellationToken);
                Assert.False(holdings.Accounts.Single().IsWaiting);
                Assert.Empty(await StaleAsync(tool, tenantId, cancellationToken));
            }
        }

        [Fact]
        public async Task OnStalePricesTheSharesAreFiguredAllTheSameAndOneAlertSaysSo()
        {
            // Founder, December 24: the shares come from the price table as it is; stale prices are one alert, never a decision.
            var cancellationToken = TestContext.Current.CancellationToken;
            var monday = NextMarketDay();
            var (server, tool, tenantId) = await StartAsync(Allocating, At(monday, 11), MarketCalendar.CloseTime(MarketCalendar.PreviousMarketDay(monday)), cancellationToken);
            await using (server)
            {
                await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 2);
                var alert = Assert.Single(await OrderRoutingTests.WaitForAsync(() => StaleAsync(tool, tenantId, cancellationToken), found => found.Count > 0));
                Assert.Equal((Joe10Account.HouseholdId, AlertSeverity.Warning, "Prices are stale."), (alert.NodeId, alert.Severity, alert.Message));
                Assert.False((await tool.GetHoldingsAsync(tenantId, cancellationToken)).Accounts.Single().IsWaiting);

                // It goes when every price is of the moment again.
                Publish(server, tenantId, At(monday, 11));
                await OrderRoutingTests.WaitForAsync(() => StaleAsync(tool, tenantId, cancellationToken), found => found.Count == 0);
            }
        }

        [Fact]
        public async Task AtTheRunStalePricesAreTradedOn()
        {
            // The feed stopped at noon; the run at 3:55 orders at noon's prices, and the alert stands.
            var cancellationToken = TestContext.Current.CancellationToken;
            var monday = NextMarketDay();
            var run = MarketCalendar.CloseTime(monday).AddMinutes(-4);
            var (server, tool, tenantId) = await StartAsync(["--Services:StartOn=rules,trading"], run, run.AddHours(-3), cancellationToken);
            await using (server)
            {
                var orders = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2);
                Assert.All(orders.Orders, order => Assert.Equal(100m, order.Legs.Single().SizingPrice));
                Assert.Single(await OrderRoutingTests.WaitForAsync(() => StaleAsync(tool, tenantId, cancellationToken), found => found.Count > 0));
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

        private static async Task<(ServerFixture Server, LedgerApiClient Tool, Guid TenantId)> StartAsync(string[] args, DateTimeOffset now, DateTimeOffset pricedAt, CancellationToken cancellationToken)
        {
            var server = ServerFixture.With(args, services => services.AddSingleton<TimeProvider>(new Clock(now)));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            Publish(server, tenantId, pricedAt);

            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            return (server, tool, tenantId);
        }

        private static void Publish(ServerFixture server, Guid tenantId, DateTimeOffset pricedAt)
        {
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            foreach (var ticker in new[] { "AAA", "BBB" })
            {
                partition.PublishPrice(new server::AtlasLedger.Model.Primary.Price { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = CurrencyCode.UnitedStatesDollar, Last = 100m, AsOf = pricedAt });
            }
        }

        private static async Task<IReadOnlyList<AlertDto>> StaleAsync(LedgerApiClient tool, Guid tenantId, CancellationToken cancellationToken) =>
            [.. (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).Where(alert => alert.Rule == BreachRules.StalePrices)];

        private static DateTimeOffset At(DateOnly day, int hour)
        {
            var local = day.ToDateTime(new TimeOnly(hour, 0));
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
        }

        private static DateOnly NextMarketDay()
        {
            var day = Saturday.AddDays(2);
            while (!MarketCalendar.IsMarketDay(day) || MarketCalendar.EarlyCloses.Contains(day))
            {
                day = day.AddDays(1);
            }

            return day;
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
