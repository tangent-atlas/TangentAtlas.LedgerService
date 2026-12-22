// <copyright file="CommunityEndpointTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;

    using System;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Model;
    using Xunit;

    /// <summary>
    /// Profiles and publishing over HTTP, with real tokens: a person reaches only their own, publishes only from a household
    /// they belong to, and can always take it down.
    /// </summary>
    public sealed class CommunityEndpointTests : IClassFixture<BearerTokenTests.Server>
    {
        private const string Everything = "Ledger.Read Ledger.Write";

        private readonly BearerTokenTests.Server server;

        /// <summary>Initializes a new instance of the <see cref="CommunityEndpointTests"/> class.</summary>
        /// <param name="server">The server.</param>
        public CommunityEndpointTests(BearerTokenTests.Server server)
        {
            this.server = server;
        }

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task APersonNamesThemselvesAndAnotherCannotTakeTheName()
        {
            using var ann = this.Person(Guid.NewGuid());
            using var bob = this.Person(Guid.NewGuid());
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(ann.GetAsync("v1/me/profile", Token)));

            using var set = await ann.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest("  Green   Heron "), Token);
            Assert.Equal(HttpStatusCode.OK, set.StatusCode);
            var profile = await set.Content.ReadFromJsonAsync<PublicProfile>(Token);
            Assert.Equal("Green Heron", profile!.DisplayName);
            Assert.Null(profile.AvatarId);
            Assert.Equal(profile, await ann.GetFromJsonAsync<PublicProfile>("v1/me/profile", Token));

            Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(bob.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest("green_her0n"), Token)));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(bob.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest("Tangent Atlas"), Token)));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(ann.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest("Grey Heron"), Token)));   // too soon
        }

        [Fact]
        public async Task OnlyAPictureOfTheRightKindIsKeptAndItIsMadeAnew()
        {
            using var ann = this.Person(Guid.NewGuid());
            using var bob = this.Person(Guid.NewGuid());
            var good = Square(256);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(PutPictureAsync(ann, good)));   // no profile yet
            await SetNameAsync(ann, "White Egret");

            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(PutPictureAsync(ann, Square(255))));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(PutPictureAsync(ann, "<svg/>"u8.ToArray())));
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, await StatusAsync(PutPictureAsync(ann, good, "image/svg+xml")));
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await StatusAsync(PutPictureAsync(ann, new byte[(300 * 1024) + 1])));
            using (var unmeasured = new StreamContent(new Unmeasured(new byte[(300 * 1024) + 1])))
            {
                unmeasured.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                Assert.Equal(HttpStatusCode.RequestEntityTooLarge, await StatusAsync(ann.PutAsync("v1/me/profile/avatar", unmeasured, Token)));
            }

            Assert.Null((await ann.GetFromJsonAsync<PublicProfile>("v1/me/profile", Token))!.AvatarId);

            // What follows the picture in the file isn't in what is served.
            using var set = await PutPictureAsync(ann, [.. good, .. "hidden after the end"u8]);
            Assert.Equal(HttpStatusCode.OK, set.StatusCode);
            var avatar = (await set.Content.ReadFromJsonAsync<PublicProfile>(Token))!.AvatarId;
            using var served = await bob.GetAsync($"v1/avatars/{avatar}", Token);
            Assert.Equal("image/png", served.Content.Headers.ContentType!.MediaType);
            Assert.Contains("nosniff", served.Headers.GetValues("X-Content-Type-Options"));
            Assert.Equal(good, await served.Content.ReadAsByteArrayAsync(Token));

            Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(ann.DeleteAsync("v1/me/profile/avatar", Token)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(bob.GetAsync($"v1/avatars/{avatar}", Token)));
        }

        [Fact]
        public async Task AMemberPublishesOnePortfolioAndTakesItDownEvenAfterLeaving()
        {
            Guid ann = Guid.NewGuid(), bob = Guid.NewGuid(), annsUser = Guid.NewGuid();
            Guid growth = Guid.NewGuid(), income = Guid.NewGuid(), closed = Guid.NewGuid(), account = Guid.NewGuid();
            Guid home = Guid.NewGuid(), elsewhere = Guid.NewGuid();
            var tool = this.Tool();
            await tool.ApplyAsync(
                home,
                Household(growth, income)
                    .Insert("Node", Node(closed, NodeType.Portfolio, NodeStatus.Closed))
                    .Insert("Node", Node(account, NodeType.Account))
                    .Insert("User", new UserDto { UserId = annsUser, IdentityIssuer = BearerTokenTests.Authority, IdentitySubject = ann.ToString() })
                    .Insert("User", new UserDto { UserId = Guid.NewGuid(), IdentityIssuer = BearerTokenTests.Authority, IdentitySubject = bob.ToString() }),
                Token);
            var theirs = Guid.NewGuid();
            await tool.ApplyAsync(elsewhere, Household(theirs), Token);
            using var annsClient = this.Person(ann);
            using var bobsClient = this.Person(bob);

            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(PublishAsync(annsClient, home, growth)));   // no profile yet
            await SetNameAsync(annsClient, "Night Jar");
            await SetNameAsync(bobsClient, "Sand Piper");

            using var published = await PublishAsync(annsClient, home, growth);
            Assert.Equal(HttpStatusCode.OK, published.StatusCode);
            var entry = await published.Content.ReadFromJsonAsync<LeaderboardEntry>(Token);
            Assert.Equal((home, growth, "Steady"), (entry!.TenantId, entry.PortfolioId, entry.PublicName));
            Assert.Equal(entry, await annsClient.GetFromJsonAsync<LeaderboardEntry>("v1/me/leaderboard-entry", Token));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(bobsClient.GetAsync("v1/me/leaderboard-entry", Token)));
            Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(PublishAsync(bobsClient, home, growth)));

            // On the board at once, with no figures yet, and nothing that says where it came from.
            var text = await bobsClient.GetStringAsync("v1/leaderboard", Token);
            Assert.Contains("Night Jar", text, StringComparison.Ordinal);
            foreach (var secret in new[] { home.ToString(), growth.ToString(), annsUser.ToString(), ann.ToString(), "Smith" })
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }

            var yours = (await annsClient.GetFromJsonAsync<Leaderboard>("v1/leaderboard?page=2", Token))!;
            Assert.Empty(yours.Rows);
            Assert.Equal(("Night Jar", "Steady", null, null, 0), (yours.Yours!.DisplayName, yours.Yours.PublicName, yours.Yours.Rank, yours.Yours.SharpeRatio, yours.Yours.Days));
            Assert.Null((await bobsClient.GetFromJsonAsync<Leaderboard>("v1/leaderboard", Token))!.Yours);

            // Not a household of theirs, not a portfolio of this one, not a portfolio, not open, and not a name.
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(PublishAsync(annsClient, elsewhere, theirs)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(PublishAsync(annsClient, home, theirs)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(PublishAsync(annsClient, home, account)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(PublishAsync(annsClient, home, closed)));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(PublishAsync(annsClient, home, income, name: " ")));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(PublishAsync(annsClient, home, income, wording: " ")));
            Assert.Equal(entry, await annsClient.GetFromJsonAsync<LeaderboardEntry>("v1/me/leaderboard-entry", Token));

            // A second portfolio replaces the first, which someone else may then publish.
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(PublishAsync(annsClient, home, income)));
            Assert.Equal(income, (await annsClient.GetFromJsonAsync<LeaderboardEntry>("v1/me/leaderboard-entry", Token))!.PortfolioId);
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(PublishAsync(bobsClient, home, growth)));

            // Gone from the household, they can't publish from it, and can still take theirs down.
            var user = await tool.GetAsync<UserDto>(home, "User", annsUser.ToString(), Token);
            await tool.ApplyAsync(home, new LedgerScript().Delete("User", new { user.UserId }, user.RowVersion), Token);
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(PublishAsync(annsClient, home, income)));
            Assert.Equal(HttpStatusCode.NoContent, await StatusAsync(annsClient.DeleteAsync("v1/me/leaderboard-entry", Token)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(annsClient.GetAsync("v1/me/leaderboard-entry", Token)));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(bobsClient.GetAsync("v1/me/leaderboard-entry", Token)));
        }

        [Fact]
        public async Task APersonAddsASecurityButCannotChangeWhatOneIsWorth()
        {
            var (home, ann, fund, account) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var tool = this.Tool();
            await tool.ApplyAsync(home, Household(Guid.NewGuid()).Insert("User", new UserDto { UserId = Guid.NewGuid(), IdentityIssuer = BearerTokenTests.Authority, IdentitySubject = ann.ToString() }), Token);
            using var annsClient = this.Person(ann);
            var person = new LedgerApiClient(annsClient, caller: null);

            // As the website adds them: a new listing with its ticker, and a new account's number.
            static AssetDto Fund(Guid assetId) => new() { AssetId = assetId, AssetType = AssetType.Fund, QuoteCurrency = CurrencyCode.PlayMoney, QuantityFactor = 1m, PriceFactor = 1m };
            await person.ApplyAsync(
                home,
                new LedgerScript()
                    .Insert("Node", Node(fund, NodeType.Asset))
                    .Insert("Asset", Fund(fund))
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "SPY", Currency = CurrencyCode.PlayMoney, NodeId = fund })
                    .Insert("Node", Node(account, NodeType.Account))
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = "0010", NodeId = account }),
                Token);

            var asset = await tool.GetAsync<AssetDto>(home, "Asset", fund.ToString(), Token);
            var symbol = (await tool.ListAsync<SymbolDto>(home, "Symbol", Token)).Single(row => row.Code == "SPY");
            var key = new { symbol.Scheme, symbol.Code, symbol.Currency };
            var other = new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "NVDA", Currency = CurrencyCode.PlayMoney, NodeId = fund };
            asset.QuantityFactor = 2m;
            foreach (var script in new[]
            {
                new LedgerScript().Update("Asset", new { asset.AssetId }, asset),
                new LedgerScript().Delete("Asset", new { asset.AssetId }, asset.RowVersion),
                new LedgerScript().Delete("Symbol", key, symbol.RowVersion),
                new LedgerScript().Insert("Symbol", other),
            })
            {
                var refused = await Assert.ThrowsAnyAsync<Exception>(() => person.ApplyAsync(home, script, Token));
                Assert.Contains("403", refused.ToString(), StringComparison.Ordinal);
            }

            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(annsClient.PostAsJsonAsync($"v1/tenants/{home}/symbol", other, Token)));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(annsClient.DeleteAsync($"v1/tenants/{home}/symbol/{symbol.Scheme}/SPY/{symbol.Currency}?rowVersion={symbol.RowVersion}", Token)));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(annsClient.PutAsJsonAsync($"v1/tenants/{home}/asset/{fund}", asset, Token)));
            Assert.Equal(1m, (await tool.GetAsync<AssetDto>(home, "Asset", fund.ToString(), Token)).QuantityFactor);

            // Someone from outside the household still learns nothing: 404.
            using var stranger = this.Person(Guid.NewGuid());
            var unknown = await Assert.ThrowsAnyAsync<Exception>(() => new LedgerApiClient(stranger, caller: null).ApplyAsync(home, new LedgerScript().Insert("Symbol", other), Token));
            Assert.Contains("404", unknown.ToString(), StringComparison.Ordinal);

            // A tool still may.
            await tool.ApplyAsync(home, new LedgerScript().Insert("Symbol", other), Token);
        }

        [Fact]
        public async Task EachRouteAsksForItsPermission()
        {
            using var stranger = this.Client(null);
            using var reader = this.Person(Guid.NewGuid(), "Ledger.Read");
            using var writer = this.Person(Guid.NewGuid(), "Ledger.Write");
            using var tool = this.Client(this.server.ToolToken(BearerTokenTests.ToolClientId));
            foreach (var path in new[] { "v1/me/profile", "v1/me/leaderboard-entry", $"v1/avatars/{Guid.NewGuid()}" })
            {
                Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(stranger.GetAsync(path, Token)));
                Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(writer.GetAsync(path, Token)));
                Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(reader.GetAsync(path, Token)));
                Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(tool.GetAsync(path, Token)));
            }

            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(stranger.GetAsync("v1/leaderboard", Token)));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(writer.GetAsync("v1/leaderboard", Token)));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(reader.GetAsync("v1/leaderboard", Token)));
            Assert.Equal(HttpStatusCode.BadRequest, await StatusAsync(reader.GetAsync("v1/leaderboard?page=0", Token)));

            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(reader.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest("Reed Warbler"), Token)));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(PutPictureAsync(reader, Square(256))));
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(reader.DeleteAsync("v1/me/leaderboard-entry", Token)));

            // A tool acting as itself is nobody: it has no profile, and can't publish for a person.
            var (home, portfolio) = (Guid.NewGuid(), Guid.NewGuid());
            await this.Tool().ApplyAsync(home, Household(portfolio), Token);
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(tool.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest("Reed Warbler"), Token)));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(PublishAsync(tool, home, portfolio)));
        }

        private static LedgerScript Household(params Guid[] portfolios) =>
            portfolios.Aggregate(new LedgerScript(), (script, portfolio) => script.Insert("Node", Node(portfolio, NodeType.Portfolio)));

        private static NodeDto Node(Guid nodeId, NodeType type, NodeStatus status = NodeStatus.Active) =>
            new() { NodeId = nodeId, DisplayName = "Smith Family IRA", FullName = "Smith Family IRA", NodeType = type, NodeStatus = status };

        private static byte[] Square(int side) => new PngPicture(side, side, [.. Enumerable.Range(0, side * side * 4).Select(index => (byte)(index / 16))]).Encode();

        private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> call)
        {
            using var answer = await call;
            return answer.StatusCode;
        }

        private static async Task SetNameAsync(HttpClient person, string name) =>
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(person.PutAsJsonAsync("v1/me/profile", new DisplayNameRequest(name), Token)));

        private static Task<HttpResponseMessage> PublishAsync(HttpClient person, Guid tenantId, Guid portfolioId, string name = "Steady", string wording = "2026-12-22") =>
            person.PutAsJsonAsync($"v1/tenants/{tenantId}/leaderboard-entry", new PublishPortfolioRequest(portfolioId, name, wording), Token);

        private static async Task<HttpResponseMessage> PutPictureAsync(HttpClient person, byte[] picture, string type = "image/png")
        {
            using var content = new ByteArrayContent(picture);
            content.Headers.ContentType = new MediaTypeHeaderValue(type);
            return await person.PutAsync("v1/me/profile/avatar", content, Token);
        }

        private HttpClient Person(Guid objectId, string scopes = Everything) => this.Client(this.server.PersonToken(objectId.ToString(), scopes));

        private HttpClient Client(string? token)
        {
            var httpClient = new HttpClient { BaseAddress = this.server.BaseAddress };
            client::AtlasLedger.Model.Ledger.AddContractHeaders(httpClient.DefaultRequestHeaders);
            httpClient.DefaultRequestHeaders.Authorization = token == null ? null : new AuthenticationHeaderValue("Bearer", token);
            return httpClient;
        }

        private LedgerApiClient Tool() => new(this.Client(this.server.ToolToken(BearerTokenTests.ToolClientId)), caller: null);

        /// <summary>A body whose length isn't known when it is sent, so the request doesn't say how long it is.</summary>
        private sealed class Unmeasured(byte[] bytes) : MemoryStream(bytes)
        {
            /// <inheritdoc/>
            public override bool CanSeek => false;
        }
    }
}
