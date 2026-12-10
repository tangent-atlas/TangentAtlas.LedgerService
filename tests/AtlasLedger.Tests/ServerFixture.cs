// <copyright file="ServerFixture.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Linq;
    using System.Net.Http;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Builder;
    using server::AtlasLedger.Server;
    using Xunit;

    /// <summary>
    /// Runs one real server for a test class, on a free local port, with a fast market feed.
    /// </summary>
    public sealed class ServerFixture : IAsyncLifetime
    {
        private readonly string[] extraArgs;

        private readonly Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? configureServices;

        private WebApplication? application;

        /// <summary>
        /// Initializes a new instance of the <see cref="ServerFixture"/> class, with the test settings.
        /// </summary>
        public ServerFixture()
            : this(Array.Empty<string>(), null)
        {
        }

        private ServerFixture(string[] extraArgs, Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? configureServices)
        {
            this.extraArgs = extraArgs;
            this.configureServices = configureServices;
        }

        /// <summary>
        /// Gets an HTTP client addressed to the server.
        /// </summary>
        public HttpClient HttpClient { get; private set; } = new HttpClient();

        /// <summary>
        /// Gets the running server's services, for what a test stands in for (the market history service publishing closes).
        /// </summary>
        public IServiceProvider Services => this.application?.Services ?? throw new InvalidOperationException("The server isn't running.");

        /// <summary>
        /// Makes a server with more settings and services than the test settings (a fixture for a class has one constructor).
        /// </summary>
        /// <param name="extraArgs">Settings that override the test settings (for example <c>--Services:StartOn=rules,broker</c>).</param>
        /// <param name="configureServices">Changes to the services, after the server's own.</param>
        /// <returns>The server, not started yet (call <see cref="InitializeAsync"/>).</returns>
        public static ServerFixture With(string[] extraArgs, Action<Microsoft.Extensions.DependencyInjection.IServiceCollection>? configureServices = null) =>
            new ServerFixture(extraArgs, configureServices);

        /// <inheritdoc/>
        public async ValueTask InitializeAsync()
        {
            this.application = AtlasLedgerServer.Build(
                new[]
                {
                    "--environment", "Development",
                    "--urls", "http://127.0.0.1:0",
                    "--MarketFeed:TickInterval=00:00:00.300",
                    "--MarketFeed:BadPrintInterval=00:00:01",
                    "--Services:StartOn=",   // every test starts with every service off, and turns on what it needs
                    "--Logging:LogLevel:Default=None",
                    "--Logging:LogLevel:Bellerophon.Runtime=None",   // appsettings.json raises it; tests stay quiet
                    "--Logging:LogLevel:Microsoft.Hosting.Lifetime=None",
                    "--Logging:LogLevel:AtlasLedger=None",

                    // appsettings.json runs Play Money after the close and fills it at the day's close (state-machine design
                    // §15); tests trade in the default window (15 minutes before the close) and fill at once, unless they say.
                    "--Broker:Schedules:Simulator:Run=-00:15:00",
                    "--Broker:Schedules:Simulator:Cutoff=00:00:00",
                    "--Broker:SimulatedFills=Immediately",
                }.Concat(this.extraArgs).ToArray(),
                this.configureServices);
            await this.application.StartAsync().ConfigureAwait(false);
            this.HttpClient = new HttpClient { BaseAddress = new Uri(this.application.Urls.First() + "/") };
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            this.HttpClient.Dispose();
            if (this.application != null)
            {
                await this.application.StopAsync().ConfigureAwait(false);
                await this.application.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
