// <copyright file="TreasuryRatesLiveTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Logging.Abstractions;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Server.Market;
    using Xunit;

    /// <summary>
    /// The risk-free rate fetched from the real Treasury by the ledger's own classes, as the five-year history asks for it
    /// (five years and three months back).  Goes to the network, so it runs only when asked for by name:
    /// <c>dotnet run --project tests\AtlasLedger.Tests -- -class AtlasLedger.Tests.TreasuryRatesLiveTests -explicit only -showLiveOutput</c>
    /// (or Run in Test Explorer).
    /// </summary>
    public sealed class TreasuryRatesLiveTests
    {
        private static CancellationToken Cancel => TestContext.Current.CancellationToken;

        private static DateOnly From => DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-5).AddMonths(-3);

        [Fact(Explicit = true)]
        public async Task TheVendorReadsFiveYearsOfRates()
        {
            using var http = LedgerClient();
            var vendor = new EodhdTreasurySource(http, Options.Create(new MarketHistoryOptions()), TimeProvider.System);

            var rates = await Report(() => vendor.GetRatesAsync(MarketHistoryOptions.RiskFreeRate, From, Cancel));

            Assert.True(rates.Count > 1200, $"Only {rates.Count} rates from {From}.");
        }

        [Fact(Explicit = true)]
        public async Task TheStoredSourceReadsFiveYearsOfRates()
        {
            using var http = LedgerClient();
            var vendor = new EodhdTreasurySource(http, Options.Create(new MarketHistoryOptions()), TimeProvider.System);
            var source = new StoredMarketHistorySource(vendor, new InMemoryMarketHistoryStore(), TimeProvider.System, NullLogger<StoredMarketHistorySource>.Instance);

            var rates = await Report(() => source.GetRatesAsync(MarketHistoryOptions.RiskFreeRate, From, Cancel));

            Assert.True(rates.Count > 1200, $"Only {rates.Count} rates from {From}.");
        }

        /// <summary>The client as the server registers it (AtlasLedgerServer.Build).</summary>
        private static HttpClient LedgerClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
            return client;
        }

        /// <summary>Runs the fetch and writes what came back, or the whole exception, to the test's output.</summary>
        private static async Task<System.Collections.Generic.IReadOnlyList<DailyRate>> Report(Func<Task<System.Collections.Generic.IReadOnlyList<DailyRate>>> fetch)
        {
            var output = TestContext.Current.TestOutputHelper!;
            try
            {
                var rates = await fetch();
                output.WriteLine(rates.Count == 0
                    ? $"No rates from {From}."
                    : $"{rates.Count} rates, {rates[0].Date} ({rates[0].Rate:P2}) through {rates[^1].Date} ({rates[^1].Rate:P2}); mean {rates.Average(rate => rate.Rate):P2}.");
                return rates;
            }
            catch (Exception exception)
            {
                output.WriteLine(exception.ToString());
                throw;
            }
        }
    }
}
