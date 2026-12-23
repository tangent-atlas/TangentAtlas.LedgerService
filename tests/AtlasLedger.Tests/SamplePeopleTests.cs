// <copyright file="SamplePeopleTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Xunit;

    /// <summary>The ten made-up people: loaded as a tool with write permission only, traded as anyone is, and put on the leaderboard by a tool alone.</summary>
    public sealed class SamplePeopleTests : IClassFixture<BearerTokenTests.Server>
    {
        private readonly BearerTokenTests.Server server;

        /// <summary>Initializes a new instance of the <see cref="SamplePeopleTests"/> class.</summary>
        /// <param name="server">The server, with real tokens.</param>
        public SamplePeopleTests(BearerTokenTests.Server server)
        {
            this.server = server;
        }

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public void EachHasAStrategyANameAndAnAccountOfTheirOwn()
        {
            Assert.Equal(10, SamplePeople.All.Count);
            Assert.Equal((3, 3, 4), (Count(ModelKind.Manual), Count(ModelKind.FixedWeights), Count(ModelKind.ConstantWeightIndex)));
            Assert.Equal(10, SamplePeople.All.Select(person => person.TenantId).Distinct().Count());
            Assert.Equal(10, SamplePeople.All.Select(person => person.AccountNumber).Distinct().Count());
            Assert.Equal(10, SamplePeople.All.Select(person => DisplayNameRules.KeyOf(person.DisplayName)).Distinct().Count());
            Assert.All(SamplePeople.All, person => Assert.Empty(DisplayNameRules.ProblemsWith(person.DisplayName)));
            Assert.All(SamplePeople.All.Where(person => person.Kind == ModelKind.FixedWeights), person => Assert.Equal(1m, person.Securities.Sum(security => security.Amount)));

            static int Count(ModelKind kind) => SamplePeople.All.Count(person => person.Kind == kind);
        }

        [Fact]
        public async Task TheyLoadOnceHoweverOftenTheyAreLoaded()
        {
            var brokerage = new TestBrokerage(new MarketHoursClock(), [.. SamplePeople.All.SelectMany(person => person.Securities).Select(security => security.Ticker).Distinct().Select(ticker => (ticker, 100m))]);
            await using var loading = ServerFixture.With(["--Services:StartOn=rules"], services => brokerage.AddTo(services));
            await loading.InitializeAsync();
            var tool = new LedgerApiClient(loading.HttpClient, DevelopmentCallers.Tool);
            var day = new DateOnly(2026, 12, 23);
            await SamplePeople.LoadAsync(tool, SamplePeople.All, day, TextWriter.Null, Token);
            await SamplePeople.LoadAsync(tool, SamplePeople.All, day.AddDays(1), TextWriter.Null, Token);

            foreach (var person in SamplePeople.All)
            {
                var connection = await brokerage.Book.OpenCustomerAsync(person.TenantId.ToString("N"), Token);
                var state = await brokerage.Book.GetAccountStateAsync(connection, new TangentAtlas.Brokers.BrokerAccountId(person.AccountNumber), Token);
                Assert.Equal(person.Cash, state.Cash);
                Assert.Equal(
                    person.Kind == ModelKind.Manual ? person.Securities.Select(security => (security.Ticker, security.Amount)).Order() : [],
                    state.Positions.Select(position => (position.SecurityId, position.Quantity)).Order());
            }
        }

        [Fact]
        public async Task OnlyAToolPutsThemOnTheLeaderboardAndOnlyThem()
        {
            var person = SamplePeople.All[0];
            var loader = this.Api(this.server.ToolToken(BearerTokenTests.LoaderClientId, roles: ["Ledger.Write", "Users.Write"]));
            await loader.ApplyAsync(person.TenantId, person.Household(new DateOnly(2026, 12, 23)), Token);
            await SamplePeople.PublishAsync(loader, [person], TextWriter.Null, Token);
            var again = await loader.PublishSampleAsync(person.TenantId, person.Subject, new SampleEntryRequest(person.DisplayName, person.PortfolioId, null), Token);
            Assert.Equal(person.PortfolioId, again.PortfolioId);

            using var reader = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read Ledger.Write"));
            Assert.Contains(person.DisplayName, await reader.GetStringAsync("v1/leaderboard", Token), StringComparison.Ordinal);

            // Not for a person, not even one of the household's; nor for anyone who isn't made up.
            var request = new SampleEntryRequest("Grey Plover", person.PortfolioId, null);
            var member = Guid.NewGuid();
            var tool = this.Api(this.server.ToolToken(BearerTokenTests.ToolClientId));
            await tool.InsertAsync(person.TenantId, "User", new UserDto { UserId = Guid.NewGuid(), IdentityIssuer = BearerTokenTests.Authority, IdentitySubject = member.ToString() }, Token);
            var inside = this.Api(this.server.PersonToken(member.ToString(), "Ledger.Read Ledger.Write"));
            await RefusedAsync(HttpStatusCode.Forbidden, () => inside.PublishSampleAsync(person.TenantId, person.Subject, request, Token));
            await RefusedAsync(HttpStatusCode.Forbidden, () => inside.RemoveSampleAsync(person.TenantId, person.Subject, Token));
            await RefusedAsync(HttpStatusCode.NotFound, () => tool.PublishSampleAsync(person.TenantId, member.ToString(), request, Token));

            await SamplePeople.UnpublishAsync(loader, [person], TextWriter.Null, Token);
            Assert.DoesNotContain(person.DisplayName, await reader.GetStringAsync("v1/leaderboard", Token), StringComparison.Ordinal);
        }

        private static async Task RefusedAsync(HttpStatusCode expected, Func<Task> call) =>
            Assert.Equal(expected, (await Assert.ThrowsAsync<LedgerApiException>(call)).StatusCode);

        private HttpClient Client(string token)
        {
            var httpClient = new HttpClient { BaseAddress = this.server.BaseAddress };
            client::AtlasLedger.Model.Ledger.AddContractHeaders(httpClient.DefaultRequestHeaders);
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return httpClient;
        }

        private LedgerApiClient Api(string token) => new(this.Client(token), caller: null);
    }
}
