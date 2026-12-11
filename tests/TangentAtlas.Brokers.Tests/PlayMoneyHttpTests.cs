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
        public async Task AnUnknownOrderTypeIsRefusedNotGuessed()
        {
            await using var fixture = new PlayMoneyHttpFixture();
            var request = new BrokerOrderRequest("x", fixture.Other.Id, BrokerSide.Buy, 1, (BrokerOrderType)99);

            var refusal = await Assert.ThrowsAsync<BrokerException>(() => fixture.Broker.PreviewAsync(fixture.Connection, fixture.Account, [request], Token));

            Assert.Equal(BrokerFailureKind.Refused, refusal.Kind);
        }
    }
}
