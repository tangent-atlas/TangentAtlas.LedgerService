// <copyright file="HouseholdTests.cs" company="Tangent Atlas">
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
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Server.People;
    using Xunit;
    using ServerLedger = server::AtlasLedger.Model.Ledger;

    /// <summary>A new customer's household: one each, theirs alone, and made only for someone who has none.</summary>
    public sealed class HouseholdTests : IClassFixture<BearerTokenTests.Server>
    {
        private const string Path = "v1/me/household";

        private readonly BearerTokenTests.Server server;

        /// <summary>Initializes a new instance of the <see cref="HouseholdTests"/> class.</summary>
        /// <param name="server">The server.</param>
        public HouseholdTests(BearerTokenTests.Server server)
        {
            this.server = server;
        }

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task SomeoneNewGetsOneHouseholdHoweverOftenTheyAsk()
        {
            using var ann = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read Ledger.Write"));
            Assert.Empty((await ann.GetFromJsonAsync<Guid[]>("v1/me/tenants", Token))!);

            var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => AskAsync(ann)));
            var tenantId = Assert.Single(answers.Distinct());
            Assert.Equal(tenantId, Assert.Single((await ann.GetFromJsonAsync<Guid[]>("v1/me/tenants", Token))!));

            var partition = this.server.Services.GetRequiredService<ServerLedger>().FindPartition(tenantId)!;
            lock (partition.SyncRoot)
            {
                Assert.Single(partition.Users);
                Assert.Single(partition.Nodes, node => node.NodeType == NodeType.Household);
                Assert.Equal(CurrencyAssets.All.Count, partition.Cashes.Count);
                Assert.Empty(partition.Portfolios);
                Assert.Empty(partition.Accounts);
            }

            // Another person's is another household, and neither can see into the other's.
            using var bob = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read Ledger.Write"));
            Assert.NotEqual(tenantId, await AskAsync(bob));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(bob.GetAsync($"v1/tenants/{tenantId}/me", Token)));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(ann.GetAsync($"v1/tenants/{tenantId}/me", Token)));
        }

        [Fact]
        public async Task AMemberKeepsTheHouseholdTheyHave()
        {
            using var member = this.Client(this.server.PersonToken(BearerTokenTests.MemberObjectId, "Ledger.Read Ledger.Write"));
            Assert.Equal(this.server.FirmA, await AskAsync(member));
        }

        [Fact]
        public async Task SomeoneTakenOutOfTheirHouseholdIsNotLetBackIn()
        {
            using var ann = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read Ledger.Write"));
            var partition = this.server.Services.GetRequiredService<ServerLedger>().FindPartition(await AskAsync(ann))!;
            lock (partition.SyncRoot)
            {
                var user = partition.Users.Single();
                using var transaction = partition.BeginTransaction();
                transaction.DeleteUser(user.UserId, user.RowVersion);
                transaction.Commit();
            }

            Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(ann.PutAsync(Path, null, Token)));
        }

        [Fact]
        public async Task OnlyAPersonWhoMayWriteGetsOne()
        {
            using var stranger = this.Client(null);
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(stranger.PutAsync(Path, null, Token)));
            using var reader = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read"));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(reader.PutAsync(Path, null, Token)));
            using var tool = this.Client(this.server.ToolToken(BearerTokenTests.ToolClientId));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(tool.PutAsync(Path, null, Token)));
        }

        [Fact]
        public async Task NobodyGetsOneUnlessTheServerIsToldTo()
        {
            var ledger = new ServerLedger();
            Assert.IsType<NotFoundResult>((await new HouseholdController(ledger, Options.Create(new HouseholdOptions())).SetAsync(Token)).Result);
            Assert.Empty(ledger.Partitions);
        }

        private static async Task<Guid> AskAsync(HttpClient person)
        {
            using var answer = await person.PutAsync(Path, null, Token);
            answer.EnsureSuccessStatusCode();
            return (await answer.Content.ReadFromJsonAsync<HouseholdDto>(Token))!.TenantId;
        }

        private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> sending)
        {
            using var response = await sending;
            return response.StatusCode;
        }

        private HttpClient Client(string? token)
        {
            var client = new HttpClient { BaseAddress = this.server.BaseAddress };
            client.DefaultRequestHeaders.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
            return client;
        }
    }
}
