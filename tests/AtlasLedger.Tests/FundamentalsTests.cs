// <copyright file="FundamentalsTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.TestData;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Market;
    using Xunit;

    /// <summary>
    /// A security's fundamentals (the holding page; founder, December 11): read defensively from the vendor's answer, only
    /// figures it reports, held a day for the server, and served under the tenant's route.  The answers here are made up: the
    /// vendor's own never go into this repository.
    /// </summary>
    public sealed class FundamentalsTests
    {
        private const string Answer = """
            {
              "General": { "Code": "EXMP", "CurrencyCode": "USD", "Sector": "Technology", "Industry": "Widgets",
                           "AddressData": { "Street": "1 Main St", "City": "Springfield", "State": "IL", "Country": "United States", "ZIP": "62701" } },
              "Highlights": { "MarketCapitalization": 123456789000, "PERatio": "21.5", "DividendYield": 0.0125,
                              "WallStreetTargetPrice": 999, "EPSEstimateNextYear": 9 },
              "SharesStats": { "SharesOutstanding": 1000000000 },
              "Technicals": { "52WeekHigh": 150.25, "52WeekLow": "NA", "Beta": 1.1 }
            }
            """;

        private const string Earnings = """
            { "earnings": [
                { "code": "EXMP.US", "report_date": "2026-12-01", "estimate": 1.2 },
                { "code": "EXMP.US", "report_date": "2027-02-04", "estimate": 1.3 },
                { "code": "EXMP.US", "report_date": "2027-01-28", "estimate": 1.3 } ] }
            """;

        [Fact]
        public void TheVendorsFiguresAreReadAndItsEstimatesLeftOut()
        {
            using var answer = JsonDocument.Parse(Answer);
            using var earnings = JsonDocument.Parse(Earnings);
            var at = new DateTimeOffset(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

            var read = EodhdFundamentalsSource.Read("EXMP", answer.RootElement, earnings.RootElement, new DateOnly(2026, 12, 11), at);

            Assert.Equal(
                new SecurityFundamentalsDto("EXMP", "USD", "Technology", "Widgets", "Springfield, IL, United States", 123_456_789_000m, 1_000_000_000m, 21.5m, 0.0125m, null, 150.25m, new DateOnly(2027, 1, 28), at),
                read);   // "NA" is none; the next report is the first on or after today
        }

        [Fact]
        public void AnAnswerWithNothingInItIsAllNone()
        {
            using var answer = JsonDocument.Parse("""{ "General": { "Sector": "NA" }, "Highlights": { "PERatio": 0 } }""");

            var read = EodhdFundamentalsSource.Read("EXMP", answer.RootElement, default, new DateOnly(2026, 12, 11), DateTimeOffset.UnixEpoch);

            Assert.Equal(new SecurityFundamentalsDto("EXMP", null, null, null, null, null, null, null, null, null, null, null, DateTimeOffset.UnixEpoch), read);
        }

        [Fact]
        public async Task EachSecurityIsAskedForAtMostOnceADay()
        {
            var clock = new Clock { Now = new DateTimeOffset(2026, 12, 11, 15, 0, 0, TimeSpan.Zero) };
            var source = new CountingSource();
            var book = new FundamentalsBook(source, clock);

            await book.GetAsync("EXMP", TestContext.Current.CancellationToken);
            await book.GetAsync("exmp", TestContext.Current.CancellationToken);
            clock.Now += TimeSpan.FromHours(23);
            await book.GetAsync("EXMP", TestContext.Current.CancellationToken);
            Assert.Equal(1, source.Asked);

            clock.Now += TimeSpan.FromHours(2);
            await book.GetAsync("EXMP", TestContext.Current.CancellationToken);
            Assert.Equal(2, source.Asked);
        }

        [Fact]
        public async Task AMemberGetsThemUnderTheTenantsRoute()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With([], services => services.AddSingleton(new FundamentalsBook(new CountingSource(), TimeProvider.System)));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(Joe10State.Generic(DateTimeOffset.UtcNow.AddDays(-3))), cancellationToken);

            using var found = await GetAsync(tool, server, $"v1/tenants/{tenantId}/securities/EXMP/fundamentals", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, found.StatusCode);
            using var json = JsonDocument.Parse(await found.Content.ReadAsStringAsync(cancellationToken));
            Assert.Equal("Technology", json.RootElement.GetProperty("sector").GetString());

            using var none = await GetAsync(tool, server, $"v1/tenants/{tenantId}/securities/NONE/fundamentals", cancellationToken);
            using var unknown = await GetAsync(tool, server, $"v1/tenants/{Guid.NewGuid()}/securities/EXMP/fundamentals", cancellationToken);
            using var bad = await GetAsync(tool, server, $"v1/tenants/{tenantId}/securities/{Uri.EscapeDataString("A B")}/fundamentals", cancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }

        [Fact]
        public async Task WithoutTheVendorsTokenThereAreNone()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With([]);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(Joe10State.Generic(DateTimeOffset.UtcNow.AddDays(-3))), cancellationToken);

            using var answer = await GetAsync(tool, server, $"v1/tenants/{tenantId}/securities/EXMP/fundamentals", cancellationToken);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, answer.StatusCode);
        }

        private static async Task<HttpResponseMessage> GetAsync(LedgerApiClient tool, ServerFixture server, string path, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            client::AtlasLedger.Model.Ledger.AddContractHeaders(request.Headers);
            await tool.AuthorizeAsync(request, cancellationToken);
            return await server.HttpClient.SendAsync(request, cancellationToken);
        }

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; }

            public override DateTimeOffset GetUtcNow() => this.Now;
        }

        /// <summary>A made-up vendor: EXMP has fundamentals, nothing else does.</summary>
        private sealed class CountingSource : IFundamentalsSource
        {
            public int Asked { get; private set; }

            public Task<SecurityFundamentalsDto?> GetAsync(string ticker, CancellationToken cancellationToken)
            {
                this.Asked++;
                return Task.FromResult(ticker.Equals("EXMP", StringComparison.OrdinalIgnoreCase)
                    ? new SecurityFundamentalsDto("EXMP", "USD", "Technology", "Widgets", null, null, null, null, null, null, null, null, DateTimeOffset.UnixEpoch)
                    : null);
            }
        }
    }
}
