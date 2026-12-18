// <copyright file="PlayMoneyHttpFixture.cs" company="Tangent Atlas">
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
    using TangentAtlas.Testing;

    /// <summary>
    /// The Play Money Brokerage as a service on a free local port, reached through its HTTP adapter: the same books and clock as
    /// <see cref="PlayMoneyFixture"/>, which drives them, so every test that passes in-process must pass over the wire.
    /// </summary>
    public sealed class PlayMoneyHttpFixture : BrokerFixture, IAsyncDisposable
    {
        private const string OperatorKey = "test-operator-key";
        private readonly PlayMoneyFixture inner;
        private readonly WebApplication app;
        private readonly HttpClient http;
        private readonly PlayMoneyHttpBroker broker;

        /// <summary>Initializes a new instance of the <see cref="PlayMoneyHttpFixture"/> class.</summary>
        /// <param name="options">How the Brokerage behaves.</param>
        public PlayMoneyHttpFixture(PlayMoneyOptions? options = null)
        {
            this.inner = new PlayMoneyFixture(options);
            this.app = PlayMoneyServer.Build(
                ["--urls", "http://127.0.0.1:0", "--PlayMoney:Market:Enabled=false", $"--PlayMoney:OperatorKey={OperatorKey}"],
                services =>
                {
                    new LogCapture().ReplaceProviders(services);   // what the Brokerage logs stays off the console
                    services.AddSingleton(this.inner.Book);
                });
            this.app.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
            this.http = new HttpClient { BaseAddress = new Uri(this.app.Urls.First() + "/") };
            var limits = PlayMoneyHttpBroker.GetLimitsAsync(this.http, CancellationToken.None).GetAwaiter().GetResult();
            this.broker = new PlayMoneyHttpBroker(this.http, limits, OperatorKey);
        }

        /// <inheritdoc/>
        public override IBroker Broker => this.broker;

        /// <inheritdoc/>
        public override BrokerConnection Connection => this.inner.Connection;

        /// <inheritdoc/>
        public override BrokerConnection? StrangerConnection => this.inner.StrangerConnection;

        /// <inheritdoc/>
        public override BrokerAccountId Account => this.inner.Account;

        /// <inheritdoc/>
        public override BrokerSecurity Held => this.inner.Held;

        /// <inheritdoc/>
        public override BrokerSecurity Other => this.inner.Other;

        /// <inheritdoc/>
        public override bool IsDriven => true;

        /// <inheritdoc/>
        public override DateOnly Today => this.inner.Today;

        /// <summary>Gets the service's address.</summary>
        public Uri BaseAddress => this.http.BaseAddress!;

        /// <summary>Gets the adapter, for Play Money's own requests.</summary>
        public PlayMoneyHttpBroker Adapter => this.broker;

        /// <inheritdoc/>
        public override void SetTime(TimeOnly time) => this.inner.SetTime(time);

        /// <inheritdoc/>
        public override void Advance(TimeSpan by) => this.inner.Advance(by);

        /// <inheritdoc/>
        public override void MoveToTheWeekend() => this.inner.MoveToTheWeekend();

        /// <inheritdoc/>
        public override void SetPrice(string securityId, decimal price) => this.inner.SetPrice(securityId, price);

        /// <inheritdoc/>
        public override void CloseTheDay() => this.inner.CloseTheDay();

        /// <inheritdoc/>
        public override void PayDividend(string securityId, decimal perShare) => this.inner.PayDividend(securityId, perShare);

        /// <inheritdoc/>
        public override void Split(string securityId, decimal ratio) => this.inner.Split(securityId, ratio);

        /// <inheritdoc/>
        public override void Misbehave(BrokerFault fault) => this.inner.Misbehave(fault);

        /// <inheritdoc/>
        public override BrokerConnection SignInAgain() => this.inner.SignInAgain();

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            this.http.Dispose();
            await this.app.StopAsync(CancellationToken.None);
            await this.app.DisposeAsync();
        }
    }
}
