// <copyright file="PlayMoneyDatabaseTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Infrastructure;
    using Microsoft.EntityFrameworkCore.Migrations;
    using Microsoft.Extensions.DependencyInjection;
    using TangentAtlas.Brokers.PlayMoney;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service;
    using TangentAtlas.PlayMoney.Service.Storage;
    using TangentAtlas.PlayMoney.Storage;
    using TangentAtlas.Testing;
    using Xunit;

    /// <summary>The Brokerage keeps its books in its own database: what it answered survives a restart.</summary>
    public sealed class PlayMoneyDatabaseTests
    {
        private const string OperatorKey = "test-operator-key";

        private static readonly DateOnly Day = new(2026, 12, 8);

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task TheBooksSurviveARestart()
        {
            await using var database = await PlayMoneyTestDatabase.CreateAsync(Token);
            var clock = new ManualClock(Day, new TimeOnly(10, 0));
            var options = new PlayMoneyOptions();
            var account = new BrokerAccountId("PAPER-200010");
            BrokerConnection connection;
            BrokerAccountState before;
            BrokerOrder[] ordersBefore;
            PlayMoneyBook? books = null;

            await using (var first = await StartAsync(database, clock, options, book =>
            {
                books = book;
                book.AddSecurity(new BrokerSecurity("AAA", "AAA", "Alpha", BrokerSecurityKind.Stock, "XNYS", "USD"));
                book.SetPrice("AAA", 100m);
            }))
            {
                connection = await first.Broker.OpenCustomerAsync("household-1", Token);
                await first.Broker.OpenAccountAsync(connection, account, "Play account", Token);
                await first.Broker.MoveCashAsync(connection, account, "opening-cash", 10_000m, Token);
                await first.Broker.SetMarginAsync(connection, account, isMargin: true, marginLimit: 2_000m, Token);
                var previews = await first.Broker.PreviewAsync(connection, account, [new BrokerOrderRequest("ours-1", "AAA", BrokerSide.Buy, 10, BrokerOrderType.MarketOnClose)], Token);
                await first.Broker.PlaceAsync(connection, account, previews, Token);
                books!.CloseTheDay();
                await first.SaveAsync();
                before = await first.Broker.GetAccountStateAsync(connection, account, Token);
                ordersBefore = [.. (await first.Broker.GetOrdersAsync(connection, account, BrokerDateRange.Of(Day), null, Token)).Items];
            }

            await using var second = await StartAsync(database, clock, options, null);
            var after = await second.Broker.GetAccountStateAsync(connection, account, Token);
            var ordersAfter = (await second.Broker.GetOrdersAsync(connection, account, BrokerDateRange.Of(Day), null, Token)).Items;
            var again = await second.Broker.MoveCashAsync(connection, account, "opening-cash", 10_000m, Token);
            var stillOnce = await second.Broker.GetAccountStateAsync(connection, account, Token);

            Assert.Equal(before.Cash, after.Cash);
            Assert.Equal(before.Positions, after.Positions);
            Assert.Equal(ordersBefore.Select(o => (o.OrderId, o.Status, o.FilledQuantity)), ordersAfter.Select(o => (o.OrderId, o.Status, o.FilledQuantity)));
            Assert.Equal(BrokerTransactionKind.Deposit, again.Kind);
            Assert.Equal(after.Cash, stillOnce.Cash);
            var described = Assert.Single(await second.Broker.GetAccountsAsync(connection, Token));
            Assert.True(described.IsMargin);
            Assert.Equal(2_000m, described.MarginLimit);
        }

        [Fact]
        public async Task BooksKeptInFractionsOfACentAreRoundedAndADividendPaidTwiceIsTakenBack()
        {
            // As the books stood on December 24, with made-up figures: a trade booked at a tenth of a cent, and a dividend paid
            // again by a restart.  Two dividends of different amounts on one day are both owed.
            await using var database = await PlayMoneyTestDatabase.CreateAsync(Token);
            await using (var context = PlayMoneyDbContextFactory.Create(database.ConnectionString))
            {
                await context.GetService<IMigrator>().MigrateAsync("20261211161720_DailyVolume", Token);
                await context.Database.ExecuteSqlRawAsync(
                    """
                    INSERT INTO [Security] (SecurityId, Symbol, Name, Kind, Exchange, Currency) VALUES ('AAA', 'AAA', 'Alpha', 0, 'NYSE', 'PMD');
                    INSERT INTO [Price] (SecurityId, Last, [Close], [Time]) VALUES ('AAA', 73.915, 73.915, '2026-12-22T21:00:00Z');
                    INSERT INTO [DailyClose] (SecurityId, [Day], [Close]) VALUES ('AAA', '2026-12-22', 73.915), ('BBB', '2026-12-22', 0.12345);
                    INSERT INTO [Customer] (CustomerId, CustomerKey, TokenHash) VALUES ('C-1', 'household-1', '00');
                    INSERT INTO [Account] (AccountNumber, Name, CustomerId, Cash, IsMargin, MarginLimit) VALUES ('PAPER-1', 'One', 'C-1', 976.085, 0, 0), ('PAPER-2', 'Two', 'C-1', 500, 0, 0);
                    INSERT INTO [Transaction] (TransactionId, AccountNumber, Kind, TradeDate, SettlementDate, SecurityId, Quantity, Amount, Fees, OrderId, Description, [Time], RequestKey) VALUES
                        ('TX-1', 'PAPER-1', 4, '2026-12-21', '2026-12-21', NULL, 0, 1000, 0, NULL, 'Deposit', '2026-12-21T15:00:00Z', NULL),
                        ('TX-2', 'PAPER-1', 1, '2026-12-22', '2026-12-22', 'AAA', 1, -73.915, 0, 'O-1', 'Bought 1 AAA at 73.915', '2026-12-22T22:00:00Z', NULL),
                        ('TX-3', 'PAPER-1', 2, '2026-12-24', '2026-12-24', 'AAA', 0, 20, 0, NULL, 'Dividend of 20 a share on 1 AAA', '2026-12-24T13:00:00Z', NULL),
                        ('TX-4', 'PAPER-1', 2, '2026-12-24', '2026-12-24', 'AAA', 0, 10, 0, NULL, 'Dividend of 10 a share on 1 AAA', '2026-12-24T13:00:00Z', NULL),
                        ('TX-5', 'PAPER-1', 2, '2026-12-24', '2026-12-24', 'AAA', 0, 20, 0, NULL, 'Dividend of 20 a share on 1 AAA', '2026-12-24T16:49:00Z', NULL),
                        ('TX-6', 'PAPER-2', 4, '2026-12-21', '2026-12-21', NULL, 0, 500, 0, NULL, 'Deposit', '2026-12-21T15:00:00Z', NULL);
                    """,
                    Token);
                await context.Database.MigrateAsync(Token);
            }

            var rows = await new SqlPlayMoneyStore(database.ConnectionString).LoadAsync(Token);

            Assert.Equal([("PAPER-1", 956.08m), ("PAPER-2", 500m)], rows.Accounts.OrderBy(a => a.AccountNumber).Select(a => (a.AccountNumber, a.Cash)));
            Assert.All(rows.Accounts, a => Assert.Equal(a.Cash, rows.Transactions.Where(t => t.AccountNumber == a.AccountNumber).Sum(t => t.Amount)));
            Assert.Equal((-73.92m, "Bought 1 AAA at 73.915 (rounded to the cent from -73.915)"), rows.Transactions.Where(t => t.TransactionId == "TX-2").Select(t => (t.Amount, t.Description)).Single());
            Assert.Equal((-20m, "Takes back TX-5: the same dividend, paid twice"), rows.Transactions.Where(t => t.TransactionId == "TX-5-R").Select(t => (t.Amount, t.Description)).Single());
            Assert.Equal(7, rows.Transactions.Count);
            await using (var context = PlayMoneyDbContextFactory.Create(database.ConnectionString))
            {
                Assert.Equal([73.92m, 0.1235m], await context.Database.SqlQueryRaw<decimal>("SELECT [Close] AS [Value] FROM [DailyClose]").OrderByDescending(close => close).ToListAsync(Token));
            }

            Assert.Equal((73.92m, 73.92m), rows.Prices.Select(p => (p.Last, p.Close!.Value)).Single());
            Assert.Equal(new CorporateActionRow("AAA", new DateOnly(2026, 12, 24), (int)BrokerTransactionKind.Dividend), Assert.Single(rows.CorporateActions));
        }

        [Fact]
        public async Task ADividendAppliedIsKeptAcrossARestart()
        {
            await using var database = await PlayMoneyTestDatabase.CreateAsync(Token);
            await using (var context = PlayMoneyDbContextFactory.Create(database.ConnectionString))
            {
                await context.Database.MigrateAsync(Token);
            }

            var store = new SqlPlayMoneyStore(database.ConnectionString);
            var fixture = new PlayMoneyFixture();
            fixture.PayDividend("PM-AAA", 0.5m);
            var changes = fixture.Book.TakeChanges();
            await store.SaveAsync(changes, Token);
            await store.SaveAsync(changes, Token);   // a save tried again
            var restarted = new PlayMoneyBook(fixture.Clock, new PlayMoneyOptions());
            restarted.Restore(await store.LoadAsync(Token));
            var before = (await restarted.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash;
            restarted.PayDividend("PM-AAA", 0.5m);
            var sameDay = (await restarted.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash;
            fixture.Clock.Advance(TimeSpan.FromDays(1));
            restarted.PayDividend("PM-AAA", 0.5m);

            Assert.Equal(before, sameDay);
            Assert.Equal(before + 50m, (await restarted.GetAccountStateAsync(fixture.Connection, fixture.Account, Token)).Cash);
        }

        private static async Task<Running> StartAsync(PlayMoneyTestDatabase database, ManualClock clock, PlayMoneyOptions options, Action<PlayMoneyBook>? seed)
        {
            var book = new PlayMoneyBook(clock, options);
            var app = PlayMoneyServer.Build(
                ["--urls", "http://127.0.0.1:0", "--PlayMoney:Market:Enabled=false", $"--PlayMoney:OperatorKey={OperatorKey}", $"--ConnectionStrings:PlayMoney={database.ConnectionString}"],
                services =>
                {
                    new LogCapture().ReplaceProviders(services);   // what the Brokerage logs stays off the console
                    services.AddSingleton(book);
                });
            await app.StartAsync(Token);
            if (seed is not null)
            {
                seed(book);
                await app.Services.GetRequiredService<TangentAtlas.PlayMoney.Service.Storage.PlayMoneyPersistence>().FlushAsync(Token);
            }

            var http = new HttpClient { BaseAddress = new Uri(app.Urls.First() + "/") };
            var limits = await PlayMoneyHttpBroker.GetLimitsAsync(http, Token);
            return new Running(app, http, new PlayMoneyHttpBroker(http, limits, OperatorKey));
        }

        private sealed class Running(WebApplication app, HttpClient http, PlayMoneyHttpBroker broker) : IAsyncDisposable
        {
            public PlayMoneyHttpBroker Broker { get; } = broker;

            public Task SaveAsync() => app.Services.GetRequiredService<TangentAtlas.PlayMoney.Service.Storage.PlayMoneyPersistence>().FlushAsync(Token);

            public async ValueTask DisposeAsync()
            {
                http.Dispose();
                await app.StopAsync(CancellationToken.None);
                await app.DisposeAsync();
            }
        }
    }
}
