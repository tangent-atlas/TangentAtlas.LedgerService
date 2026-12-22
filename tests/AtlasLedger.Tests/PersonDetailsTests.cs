// <copyright file="PersonDetailsTests.cs" company="Tangent Atlas">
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
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.DataProtection;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Server.Community;
    using server::AtlasLedger.Server.People;
    using Xunit;

    /// <summary>
    /// A person's own details: theirs alone, encrypted where they are kept, and with identification numbers that go in and
    /// never come out.
    /// </summary>
    public sealed class PersonDetailsTests : IClassFixture<BearerTokenTests.Server>
    {
        private const string Path = "v1/me/details";

        // The Social Security Administration printed it in a pamphlet, so it belongs to nobody.
        private const string Ssn = "219-09-9999";

        private static readonly DateOnly Today = new(2026, 12, 22);

        private readonly BearerTokenTests.Server server;

        /// <summary>Initializes a new instance of the <see cref="PersonDetailsTests"/> class.</summary>
        /// <param name="server">The server.</param>
        public PersonDetailsTests(BearerTokenTests.Server server)
        {
            this.server = server;
        }

        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task ANumberGoesInAndOnlyItsEndingComesOut()
        {
            var id = Guid.NewGuid().ToString();
            using var ann = this.Client(this.server.PersonToken(id, "Ledger.Read Ledger.Write"));
            Assert.Equal(new PersonDetails(), await ann.GetFromJsonAsync<PersonDetails>(Path, Token));

            using var saved = await ann.PutAsJsonAsync(Path, new PersonDetails { DisplayName = " Annie ", FirstName = "Ann", MiddleName = " ", LastName = "Smith", TaxIdType = "Ssn", TaxId = Ssn, DateOfBirth = new DateOnly(1980, 2, 29) }, Token);
            Assert.True(saved.Headers.CacheControl!.NoStore);
            var text = await saved.Content.ReadAsStringAsync(Token);
            Assert.DoesNotContain("219", text, StringComparison.Ordinal);
            var details = (await ann.GetFromJsonAsync<PersonDetails>(Path, Token))!;
            Assert.Equal((1, "Annie", null, null, "9999"), (details.Version, details.DisplayName, details.MiddleName, details.TaxId, details.TaxIdEnding));

            // Where it is kept, it says nothing.
            var row = await this.server.Services.GetRequiredService<IPersonDetailsStore>().FindAsync(new PersonIdentity(BearerTokenTests.Authority, id), Token);
            var kept = Encoding.UTF8.GetString(row!.Value.Encrypted);
            Assert.DoesNotContain("Smith", kept, StringComparison.Ordinal);

            // A change that leaves the number out leaves it alone, and one made from an older version isn't kept.
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(ann.PutAsJsonAsync(Path, details with { LastName = "Jones" }, Token)));
            Assert.Equal(HttpStatusCode.Conflict, await StatusAsync(ann.PutAsJsonAsync(Path, details with { LastName = "Brown" }, Token)));
            details = (await ann.GetFromJsonAsync<PersonDetails>(Path, Token))!;
            Assert.Equal(("Jones", "9999"), (details.LastName, details.TaxIdEnding));

            // Another kind of number needs its own, and no kind means no number.
            Assert.Equal(HttpStatusCode.UnprocessableEntity, await StatusAsync(ann.PutAsJsonAsync(Path, details with { TaxIdType = "Itin" }, Token)));
            using var removed = await ann.PutAsJsonAsync(Path, details with { TaxIdType = null }, Token);
            Assert.Null((await removed.Content.ReadFromJsonAsync<PersonDetails>(Token))!.TaxIdEnding);
        }

        [Fact]
        public async Task NobodyElseReadsThem()
        {
            using var ann = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read Ledger.Write"));
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(ann.PutAsJsonAsync(Path, new PersonDetails { FirstName = "Ann" }, Token)));

            using var bob = this.Client(this.server.PersonToken(Guid.NewGuid().ToString(), "Ledger.Read"));
            Assert.Null((await bob.GetFromJsonAsync<PersonDetails>(Path, Token))!.FirstName);
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(bob.PutAsJsonAsync(Path, new PersonDetails(), Token)));
            using var stranger = this.Client(null);
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(stranger.GetAsync(Path, Token)));
            using var tool = this.Client(this.server.ToolToken(BearerTokenTests.ToolClientId));
            Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(tool.GetAsync(Path, Token)));
        }

        [Fact]
        public async Task TheyAreNotKeptUnlessTheServerIsToldTo()
        {
            using var services = new ServiceCollection().AddDataProtection().Services.BuildServiceProvider();
            var service = new PersonDetailsService(new InMemoryPersonDetailsStore(), services.GetRequiredService<IDataProtectionProvider>(), TimeProvider.System);
            var controller = new PersonDetailsController(service, Options.Create(new PersonDetailsOptions()), TimeProvider.System);
            Assert.IsType<NotFoundResult>((await controller.GetAsync(Token)).Result);
            Assert.IsType<NotFoundResult>((await controller.SetAsync(new PersonDetails(), Token)).Result);
        }

        [Theory]
        [InlineData("Ssn", "219099999", true)]
        [InlineData("Ssn", "219 09 9999", true)]
        [InlineData("Ssn", "000-12-3456", false)]
        [InlineData("Ssn", "666-12-3456", false)]
        [InlineData("Ssn", "900-12-3456", false)]
        [InlineData("Ssn", "219-00-9999", false)]
        [InlineData("Ssn", "219-09-0000", false)]
        [InlineData("Ssn", "21909999", false)]
        [InlineData("Itin", "912-70-1234", true)]
        [InlineData("Itin", "219-09-9999", false)]
        [InlineData("Foreign", "AB 12-34", true)]
        [InlineData("Other", "1", false)]
        public void ATaxpayerNumberIsTheKindItSays(string type, string number, bool allowed) => Assert.Equal(allowed, IsAllowed(new PersonDetails { TaxIdType = type, TaxId = number }));

        [Fact]
        public void WhatIsGivenMustBeTheKindOfThingItIs()
        {
            Assert.True(IsAllowed(new PersonDetails()));
            Assert.True(IsAllowed(new PersonDetails { HomeAddress = Home("1 Main St", "NY", "10001-1234"), Phone = "+1 (212) 555-0100", AnnualIncome = "100To200K", TrustedContactEmail = "bob@example.com" }));
            Assert.False(IsAllowed(new PersonDetails { DateOfBirth = Today.AddDays(1) }));
            Assert.False(IsAllowed(new PersonDetails { HomeAddress = Home("P.O. Box 12", "NY", "10001") }));
            Assert.True(IsAllowed(new PersonDetails { MailingAddress = Home("P.O. Box 12", "NY", "10001") }));
            Assert.False(IsAllowed(new PersonDetails { HomeAddress = Home("1 Main St", "New York", "10001") }));
            Assert.False(IsAllowed(new PersonDetails { HomeAddress = Home("1 Main St", "NY", "1001") }));
            Assert.False(IsAllowed(new PersonDetails { Phone = "call me" }));
            Assert.False(IsAllowed(new PersonDetails { TrustedContactEmail = "bob" }));
            Assert.False(IsAllowed(new PersonDetails { AnnualIncome = "A lot" }));
            Assert.False(IsAllowed(new PersonDetails { CountryOfBirth = "France" }));
            Assert.False(IsAllowed(new PersonDetails { DocumentType = "Passport" }));
            Assert.False(IsAllowed(new PersonDetails { FirstName = new string('a', 101) }));
            Assert.Null(PersonDetailsRules.Clean(new PersonDetails { HomeAddress = new PersonAddress { Street = " ", Country = "USA" } }).HomeAddress);   // only the country chosen for them
            Assert.DoesNotContain("219", new PersonDetails { TaxId = Ssn }.ToString(), StringComparison.Ordinal);
        }

        private static bool IsAllowed(PersonDetails details) => PersonDetailsRules.ProblemsWith(PersonDetailsRules.Clean(details), Today).Count == 0;

        private static PersonAddress Home(string street, string state, string code) => new() { Street = street, City = "Albany", State = state, PostalCode = code, Country = "USA" };

        private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> call)
        {
            using var answer = await call;
            return answer.StatusCode;
        }

        private HttpClient Client(string? token)
        {
            var httpClient = new HttpClient { BaseAddress = this.server.BaseAddress };
            client::AtlasLedger.Model.Ledger.AddContractHeaders(httpClient.DefaultRequestHeaders);
            httpClient.DefaultRequestHeaders.Authorization = token == null ? null : new AuthenticationHeaderValue("Bearer", token);
            return httpClient;
        }
    }
}
