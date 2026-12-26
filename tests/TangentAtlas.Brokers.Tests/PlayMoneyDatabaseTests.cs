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
    using Microsoft.Data.SqlClient;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Infrastructure;
    using Microsoft.EntityFrameworkCore.Migrations;
    using Microsoft.Extensions.DependencyInjection;
    using TangentAtlas.Brokers.PlayMoney;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service;
    using TangentAtlas.PlayMoney.Service.Storage;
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
        public async Task WhatWasSavedWithFractionsOfACentIsPutInWholeCentsAndTheTotalsAddUp()
        {
            // The Joe 100 in production, December 22: three buys of one share, each at a price with half a cent.
            await using var database = await PlayMoneyTestDatabase.CreateAsync(Token);
            await using (var context = PlayMoneyDbContextFactory.Create(database.ConnectionString))
            {
                await context.GetService<IMigrator>().MigrateAsync("20261211161720_DailyVolume", Token);
            }

            await using var connection = new SqlConnection(database.ConnectionString);
            await connection.OpenAsync(Token);
            const string Before = """
                INSERT INTO [Account] ([AccountNumber], [Name], [CustomerId], [Cash], [IsMargin], [MarginLimit]) VALUES ('A', 'Joe 100', 'C', 175060.975, 0, 0), ('B', 'Whole', 'C', 98.12, 0, 0);
                INSERT INTO [Transaction] ([TransactionId], [AccountNumber], [Kind], [TradeDate], [Quantity], [Amount], [Fees], [Description], [Time]) VALUES
                    ('1', 'A', 0, '2026-12-01', 0, 176273.23, 0, '', '2026-12-01'),
                    ('2', 'A', 0, '2026-12-22', 1, -773.915, 0, '', '2026-12-22'),
                    ('3', 'A', 0, '2026-12-22', 1, -299.945, 0, '', '2026-12-22'),
                    ('4', 'A', 0, '2026-12-22', 1, -138.395, 0, '', '2026-12-22'),
                    ('5', 'B', 0, '2026-12-22', 1, 98.12, 0, '', '2026-12-22');
                INSERT INTO [Execution] ([ExecutionId], [OrderId], [Quantity], [Price], [Time]) VALUES ('E', 'O', 1, 773.915, '2026-12-22');
                INSERT INTO [DailyClose] ([SecurityId], [Day], [Close]) VALUES ('MU', '2026-12-22', 773.915), ('PNY', '2026-12-22', 0.12345);
                INSERT INTO [Price] ([SecurityId], [Last], [Close], [Time]) VALUES ('MU', 773.915, NULL, '2026-12-22'), ('PNY', 0.12345, 1.005, '2026-12-22');
                """;
            await using (var insert = new SqlCommand(Before, connection))
            {
                await insert.ExecuteNonQueryAsync(Token);
            }

            await using (var context = PlayMoneyDbContextFactory.Create(database.ConnectionString))
            {
                await context.Database.MigrateAsync(Token);
            }

            async Task<decimal> ReadAsync(string sql)
            {
                await using var command = new SqlCommand(sql, connection);
                return (decimal)(await command.ExecuteScalarAsync(Token))!;
            }

            Assert.Equal(175_060.96m, await ReadAsync("SELECT [Cash] FROM [Account] WHERE [AccountNumber] = 'A'"));
            Assert.Equal(175_060.96m, await ReadAsync("SELECT SUM([Amount]) FROM [Transaction] WHERE [AccountNumber] = 'A'"));
            Assert.Equal(98.12m, await ReadAsync("SELECT [Cash] FROM [Account] WHERE [AccountNumber] = 'B'"));
            Assert.Equal(773.92m, await ReadAsync("SELECT [Close] FROM [DailyClose] WHERE [SecurityId] = 'MU'"));
            Assert.Equal(0.1235m, await ReadAsync("SELECT [Close] FROM [DailyClose] WHERE [SecurityId] = 'PNY'"));
            Assert.Equal(773.92m, await ReadAsync("SELECT [Last] FROM [Price] WHERE [SecurityId] = 'MU' AND [Close] IS NULL"));
            Assert.Equal(1.01m, await ReadAsync("SELECT [Close] FROM [Price] WHERE [SecurityId] = 'PNY'"));
            Assert.Equal(773.915m, await ReadAsync("SELECT [Price] FROM [Execution]"));   // as the ledger recorded the fill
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
