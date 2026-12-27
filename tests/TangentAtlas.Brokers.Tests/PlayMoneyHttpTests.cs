// <copyright file="PlayMoneyHttpTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using TangentAtlas.PlayMoney.Wire;
    using Xunit;

    /// <summary>What the Brokerage's service does beyond what the conformance tests ask.</summary>
    public sealed class PlayMoneyHttpTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task OnlyTheOperatorMayOpenCustomers()
        {
            await using var fixture = new PlayMoneyHttpFixture();
            using var http = new HttpClient { BaseAddress = fixture.BaseAddress };

            using var response = await http.PostAsync("v1/play/customers", System.Net.Http.Json.JsonContent.Create(new WireCustomerRequest("someone")), Token);
            var connection = await fixture.Adapter.OpenCustomerAsync("someone", Token);

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.False(string.IsNullOrEmpty(connection.Credential));
        }

        [Fact]
        public async Task ARefusedMovementLeavesTheOnesAskedWithItUnmadeOverHttpToo()
        {
            await using var fixture = new PlayMoneyHttpFixture();
            var before = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => fixture.Adapter.MoveAsync(fixture.Connection, fixture.Account, [new("cash", null, 100m), new("shares", fixture.Other.Id, 0.5m)], Token));
            var made = await fixture.Adapter.MoveAsync(fixture.Connection, fixture.Account, [new("cash", null, 100m), new("shares", fixture.Other.Id, 1m)], Token);
            var after = await fixture.Broker.GetAccountStateAsync(fixture.Connection, fixture.Account, Token);

            Assert.Equal((BrokerFailureKind.Refused, 2, before.Cash + 100m), (refusal.Kind, made.Count, after.Cash));
        }

        [Fact]
        public async Task HealthAndVersionAnswerWithoutAConnection()
        {
            // App Service checks /health; the release waits until /version names the commit it deployed.
            await using var fixture = new PlayMoneyHttpFixture();
            using var http = new HttpClient { BaseAddress = fixture.BaseAddress };

            using var health = await http.GetAsync("health", Token);
            var version = await http.GetStringAsync("version", Token);

            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            Assert.Equal(TangentAtlas.PlayMoney.Service.PlayMoneyServer.BuildCommit, version);
            Assert.False(string.IsNullOrEmpty(version));
        }

        [Fact]
        public async Task ABrokerageNotStartedYetIsTryLaterNotALostAnswer()
        {
            // Founder, December 11: the ledger and the broker don't depend on one another.  No connection means the request never
            // arrived, so the ledger simply asks again later, quietly.
            var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();   // a port nothing listens on
            using var http = new HttpClient { BaseAddress = new System.Uri($"http://127.0.0.1:{port}/") };

            var failure = await Assert.ThrowsAsync<BrokerException>(() => TangentAtlas.Brokers.PlayMoney.PlayMoneyHttpBroker.GetLimitsAsync(http, Token));

            Assert.Equal(BrokerFailureKind.TryLater, failure.Kind);
        }

        [Fact]
        public async Task AnUnknownOrderTypeIsRefusedNotGuessed()
        {
            await using var fixture = new PlayMoneyHttpFixture();
            var request = new BrokerOrderRequest("x", fixture.Other.Id, BrokerSide.Buy, 1, (BrokerOrderType)99);

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => fixture.Broker.PreviewAsync(fixture.Connection, fixture.Account, [request], Token));

            Assert.Equal(BrokerFailureKind.Refused, refusal.Kind);
        }
    }
}
