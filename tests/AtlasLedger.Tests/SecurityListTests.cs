// <copyright file="SecurityListTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
extern alias client;
extern alias server;

namespace AtlasLedger.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.TestData;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Market;
    using Xunit;

    /// <summary>
    /// The US securities the search offers: which of the vendor's rows are offered, how a search ranks them, and the endpoint.
    /// </summary>
    public sealed class SecurityListTests
    {
        private static readonly ListedSecurity[] Listed =
        [
            new("MSFT", "Microsoft Corporation", AssetType.Equity, "NASDAQ", "USD"),
            new("MU", "Micron Technology Inc", AssetType.Equity, "NASDAQ", "USD"),
            new("AMD", "Advanced Micro Devices Inc", AssetType.Equity, "NASDAQ", "USD"),
            new("ABNB", "Airbnb Inc", AssetType.Equity, "NASDAQ", "USD"),
            new("AB", "AllianceBernstein Holding LP", AssetType.Equity, "NYSE", "USD"),
            new("ABBV", "AbbVie Inc", AssetType.Equity, "NYSE", "USD"),
            new("SMH", "VanEck Semiconductor ETF", AssetType.Fund, "NASDAQ", "USD"),
            new("SPY", "SPDR S&P 500 ETF Trust", AssetType.Fund, "NYSE ARCA", "USD"),
        ];

        [Fact]
        public void SharesAndExchangeTradedFundsOnTheNationalExchangesAreOffered()
        {
            Assert.True(EodhdSecurityListSource.IsOffered("NASDAQ", "Common Stock", "Microsoft Corporation"));
            Assert.True(EodhdSecurityListSource.IsOffered("NYSE ARCA", "ETF", "SPDR S&P 500 ETF Trust"));
            Assert.True(EodhdSecurityListSource.IsOffered("NYSE", "Preferred Stock", "Bank of America Pref"));
            Assert.False(EodhdSecurityListSource.IsOffered("PINK", "Common Stock", "Some Pink Sheet Co"));
            Assert.False(EodhdSecurityListSource.IsOffered("NMFQS", "FUND", "A Mutual Fund"));
            Assert.False(EodhdSecurityListSource.IsOffered("NYSE", "Unit", "A SPAC Unit"));
            Assert.False(EodhdSecurityListSource.IsOffered("NASDAQ", "Common Stock", " "));
            Assert.Equal(AssetType.Fund, EodhdSecurityListSource.AssetTypeOf("ETF"));
        }

        [Fact]
        public void TheExactTickerComesFirstThenTickersStartingWithItThenWordsOfTheName()
        {
            var list = new SecurityList();
            list.Replace(Listed, DateTimeOffset.UnixEpoch);

            Assert.Equal(["AB", "ABBV", "ABNB"], list.Search("ab").Select(security => security.Code));   // exact, then shorter tickers first
            Assert.Equal(["MU", "AMD", "MSFT"], list.Search("micro").Select(security => security.Code));   // a word of the name; ties to the shorter ticker
            Assert.Equal(["SMH"], list.Search("semi etf").Select(security => security.Code));          // every word must match
            Assert.Equal(["SMH", "SPY"], list.Search("etf").Select(security => security.Code));        // a word of their names
            Assert.Empty(list.Search(" "));
            Assert.Equal(2, list.Search("a", most: 2).Count);
            Assert.Equal(["SPY", "MSFT"], list.Find(["spy", "NOPE", "msft"]).Select(security => security.Code));
        }

        [Fact]
        public async Task AMemberSearchesTheListAndAnUnknownTenantIsNotFound()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var list = new SecurityList();
            list.Replace(Listed, DateTimeOffset.UnixEpoch);
            await using var server = ServerFixture.With([], services => services.AddSingleton(list));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(Joe10State.Generic(DateTimeOffset.UtcNow.AddDays(-3))), cancellationToken);

            using var found = await GetAsync(tool, server, $"v1/tenants/{tenantId}/securities?q=airbnb", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, found.StatusCode);
            using var json = JsonDocument.Parse(await found.Content.ReadAsStringAsync(cancellationToken));
            var only = Assert.Single(json.RootElement.EnumerateArray());
            Assert.Equal("ABNB", only.GetProperty("code").GetString());
            Assert.Equal("Airbnb Inc", only.GetProperty("name").GetString());

            using var looked = await GetAsync(tool, server, $"v1/tenants/{tenantId}/securities?codes=MSFT,SPY", cancellationToken);
            using var names = JsonDocument.Parse(await looked.Content.ReadAsStringAsync(cancellationToken));
            Assert.Equal(["Microsoft Corporation", "SPDR S&P 500 ETF Trust"], names.RootElement.EnumerateArray().Select(item => item.GetProperty("name").GetString()));

            using var unknown = await GetAsync(tool, server, $"v1/tenants/{Guid.NewGuid()}/securities?q=ab", cancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        }

        private static async Task<HttpResponseMessage> GetAsync(LedgerApiClient tool, ServerFixture server, string path, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            client::AtlasLedger.Model.Ledger.AddContractHeaders(request.Headers);
            await tool.AuthorizeAsync(request, cancellationToken);
            return await server.HttpClient.SendAsync(request, cancellationToken);
        }
    }
}
