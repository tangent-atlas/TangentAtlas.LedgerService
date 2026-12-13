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
    using Microsoft.Extensions.DependencyInjection;
    using TangentAtlas.Brokers.PlayMoney;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service;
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

            await using (var first = await StartAsync(database, clock, options, book =>
            {
                book.AddSecurity(new BrokerSecurity("AAA", "AAA", "Alpha", BrokerSecurityKind.Stock, "XNYS", "USD"));
                book.SetPrice("AAA", 100m);
            }))
            {
                connection = await first.Broker.OpenCustomerAsync("household-1", Token);
                await first.Broker.OpenAccountAsync(connection, account, "Play account", Token);
                await first.Broker.MoveCashAsync(connection, account, "opening-cash", 10_000m, Token);
                await first.Broker.SetMarginAsync(connection, account, isMargin: true, marginLimit: 2_000m, Token);
                var previews = await first.Broker.PreviewAsync(connection, account, [new BrokerOrderRequest("ours-1", "AAA", BrokerSide.Buy, 10, BrokerOrderType.Market)], Token);
                await first.Broker.PlaceAsync(connection, account, previews, Token);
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
        public async Task VolumesAreKeptWithTheClosesAndAveragedInDollars()
        {
            // Founder, December 11: the made-up prices trade as often as each security does, from its dollar volume.
            await using var database = await PlayMoneyTestDatabase.CreateAsync(Token);
            await using (await StartAsync(database, new ManualClock(Day, new TimeOnly(10, 0)), new PlayMoneyOptions(), null))
            {
                // Started once, so its migrations are applied.
            }

            var store = new TangentAtlas.PlayMoney.Service.Storage.SqlPlayMoneyStore(database.ConnectionString);
            await store.SaveClosesAsync(
                [
                    new("AAA", Day.AddDays(-1), 100m, 1_000),
                    new("AAA", Day, 110m),
                    new("BBB", Day, 50m),
                ],
                Token);
            await store.SaveClosesAsync([new("AAA", Day, 110m, 3_000)], Token);   // the volume read again later

            var volumes = await store.GetDollarVolumesAsync(Day.AddDays(-5), Token);

            Assert.Equal((100_000.0 + 330_000.0) / 2, volumes["AAA"]);
            Assert.False(volumes.ContainsKey("BBB"));
        }

        private static async Task<Running> StartAsync(PlayMoneyTestDatabase database, ManualClock clock, PlayMoneyOptions options, Action<PlayMoneyBook>? seed)
        {
            var book = new PlayMoneyBook(clock, options);
            var app = PlayMoneyServer.Build(
                ["--urls", "http://127.0.0.1:0", "--Logging:LogLevel:Default=None", "--PlayMoney:Market:Enabled=false", $"--PlayMoney:OperatorKey={OperatorKey}", $"--ConnectionStrings:PlayMoney={database.ConnectionString}"],
                services => services.AddSingleton(book));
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

            public async ValueTask DisposeAsync()
            {
                http.Dispose();
                await app.StopAsync(CancellationToken.None);
                await app.DisposeAsync();
            }
        }
    }
}
