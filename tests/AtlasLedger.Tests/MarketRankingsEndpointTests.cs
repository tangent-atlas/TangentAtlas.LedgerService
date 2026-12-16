// <copyright file="MarketRankingsEndpointTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.TestData;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// The rankings endpoint (December 1): every ranking the ledger kept for an index, oldest first, for a member of the
    /// tenant; the indexes with rankings kept (December 15); and the rank command's conversion to what is kept (the top 150, the company's full value).
    /// </summary>
    public sealed class MarketRankingsEndpointTests
    {
        [Fact]
        public async Task AMemberGetsTheKeptRankingsOldestFirst()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var store = new InMemoryRankingStore();
            await store.SaveAsync("TA500", Ranking(new DateOnly(2026, 9, 11), "NVDA", "AAPL"), cancellationToken);
            await store.SaveAsync("TA500", Ranking(new DateOnly(2026, 6, 12), "NVDA", "MSFT"), cancellationToken);
            await store.SaveAsync("TA500", Ranking(new DateOnly(2026, 9, 11), "NVDA", "AAPL", "GOOGL"), cancellationToken);   // a rebuild replaces the day
            await using var server = ServerFixture.With([], services => services.AddSingleton<IRankingStore>(store));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(Joe10State.Generic(DateTimeOffset.UtcNow.AddDays(-3))), cancellationToken);

            using var answer = await GetAsync(tool, server, $"v1/tenants/{tenantId}/market/rankings", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            using var json = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(cancellationToken));
            var rankings = json.RootElement.GetProperty("rankings").EnumerateArray().ToArray();
            Assert.Equal("TA500", json.RootElement.GetProperty("indexCode").GetString());
            Assert.Equal(["2026-06-12", "2026-09-11"], rankings.Select(ranking => ranking.GetProperty("rankingDay").GetString()));
            Assert.Equal(["NVDA", "AAPL", "GOOGL"], rankings[1].GetProperty("companies").EnumerateArray().Select(company => company.GetProperty("ticker").GetString()));
            Assert.Equal(1, rankings[1].GetProperty("companies")[0].GetProperty("rank").GetInt32());

            using var unknown = await GetAsync(tool, server, $"v1/tenants/{Guid.NewGuid()}/market/rankings", cancellationToken);
            using var malformed = await GetAsync(tool, server, $"v1/tenants/{tenantId}/market/rankings?index=TA-500", cancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        }

        [Fact]
        public async Task AnyIndexWithRankingsIsServedAndListed()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var store = new InMemoryRankingStore();
            await store.SaveAsync("TA500", Ranking(new DateOnly(2026, 9, 11), "NVDA", "AAPL"), cancellationToken);
            await store.SaveAsync("TA500Q", Ranking(new DateOnly(2026, 9, 11), "AAPL", "MSFT"), cancellationToken);
            await using var server = ServerFixture.With([], services => services.AddSingleton<IRankingStore>(store));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(Joe10State.Generic(DateTimeOffset.UtcNow.AddDays(-3))), cancellationToken);

            using var indexes = await GetAsync(tool, server, $"v1/tenants/{tenantId}/market/rankings/indexes", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, indexes.StatusCode);
            using var listed = JsonDocument.Parse(await indexes.Content.ReadAsStringAsync(cancellationToken));
            Assert.Equal(["TA500", "TA500Q"], listed.RootElement.GetProperty("indexCodes").EnumerateArray().Select(code => code.GetString()));

            using var quality = await GetAsync(tool, server, $"v1/tenants/{tenantId}/market/rankings?index=ta500q", cancellationToken);
            using var answer = JsonDocument.Parse(await quality.Content.ReadAsStringAsync(cancellationToken));
            Assert.Equal("TA500Q", answer.RootElement.GetProperty("indexCode").GetString());
            Assert.Equal(["AAPL", "MSFT"], answer.RootElement.GetProperty("rankings")[0].GetProperty("companies").EnumerateArray().Select(company => company.GetProperty("ticker").GetString()));

            using var none = await GetAsync(tool, server, $"v1/tenants/{tenantId}/market/rankings?index=SP500", cancellationToken);
            using var empty = JsonDocument.Parse(await none.Content.ReadAsStringAsync(cancellationToken));
            Assert.Equal(HttpStatusCode.OK, none.StatusCode);
            Assert.Empty(empty.RootElement.GetProperty("rankings").EnumerateArray());

            using var stranger = await GetAsync(tool, server, $"v1/tenants/{Guid.NewGuid()}/market/rankings/indexes", cancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
        }

        [Fact]
        public void TheCommandKeepsEachRankingsTop150()
        {
            var companies = Enumerable.Range(1, 300).Select(rank => new RankedCompany(rank, $"C{rank}", $"{rank}", $"Company {rank}", "NYSE", 10m, 1_000m, 1_000_000m - rank)).ToList();

            var kept = RankingCommand.ToStored(new Ranking(new DateOnly(2026, 9, 11), new DateOnly(2026, 9, 11), companies, 1_000, []));

            Assert.Equal(RankingCommand.Keep, kept.Companies.Count);
            Assert.Equal(new RankingEntry(1, "C1", "1", "Company 1", "NYSE", 999_999m), kept.Companies[0]);
        }

        private static StoredRanking Ranking(DateOnly day, params string[] tickers) =>
            new(day, day, [.. tickers.Select((ticker, index) => new RankingEntry(index + 1, ticker, $"{index}", ticker, "NASDAQ", 1_000_000_000m * (tickers.Length - index)))]);

        private static async Task<HttpResponseMessage> GetAsync(LedgerApiClient tool, ServerFixture server, string path, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            client::AtlasLedger.Model.Ledger.AddContractHeaders(request.Headers);
            await tool.AuthorizeAsync(request, cancellationToken);
            return await server.HttpClient.SendAsync(request, cancellationToken);
        }
    }
}
