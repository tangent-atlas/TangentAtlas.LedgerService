// <copyright file="LocalPersonTests.cs" company="Tangent Atlas">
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
    using System.Threading.Tasks;
    using client::AtlasLedger.Client.Api;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server;
    using Xunit;
    using Primary = server::AtlasLedger.Model.Primary;

    /// <summary>
    /// The website's requests on a developer's computer, without sign-in: they act as the ledger's one person, in the
    /// Development environment only, and from this computer only.
    /// </summary>
    public sealed class LocalPersonTests
    {
        private const string Authority = "https://00000000-0000-0000-0000-00000000c1a0.ciamlogin.com/00000000-0000-0000-0000-00000000c1a0/v2.0";

        /// <summary>In Development the request reads the one person's tenants, and no other's.</summary>
        /// <returns>A task that completes when the test is done.</returns>
        [Fact]
        public async Task InDevelopmentItActsAsTheLedgersOnePerson()
        {
            await using var application = await StartAsync("Development");
            var household = AddTenant(application, "c3");
            AddTenant(application);
            using var request = Request(application);
            using var http = new HttpClient();
            using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(new[] { household }, await response.Content.ReadFromJsonAsync<Guid[]>(TestContext.Current.CancellationToken) ?? []);
        }

        /// <summary>Outside Development the header means nothing.</summary>
        /// <returns>A task that completes when the test is done.</returns>
        [Fact]
        public async Task OutsideDevelopmentItIsRefused()
        {
            await using var application = await StartAsync("Production");
            AddTenant(application, "c3");
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusOf(Request(application)));
        }

        /// <summary>With nobody in the ledger, or more than one person, nobody is signed in.</summary>
        /// <param name="people">How many people the ledger has.</param>
        /// <returns>A task that completes when the test is done.</returns>
        [Theory]
        [InlineData(0)]
        [InlineData(2)]
        public async Task ItNeverGuessesWhoThePersonIs(int people)
        {
            await using var application = await StartAsync("Development");
            AddTenant(application, Enumerable.Range(1, people).Select(person => $"c{person}").ToArray());
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusOf(Request(application)));
        }

        /// <summary>A request naming another host (a web page's, by a name that resolves here), one with a token that isn't good, and the other development callers are refused.</summary>
        /// <returns>A task that completes when the test is done.</returns>
        [Fact]
        public async Task OnlyThisComputersOwnRequestsAreAccepted()
        {
            await using var application = await StartAsync("Development");
            AddTenant(application, "c3");
            var elsewhere = Request(application);
            elsewhere.Headers.Host = "attacker.example";
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusOf(elsewhere));
            var tokened = Request(application);
            tokened.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-token");
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusOf(tokened));
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusOf(Request(application, DevelopmentCallers.Tool)));
            Assert.Equal(HttpStatusCode.Unauthorized, await StatusOf(Request(application, DevelopmentCallers.Advisor)));
        }

        private static async Task<HttpStatusCode> StatusOf(HttpRequestMessage request)
        {
            using (request)
            {
                using var http = new HttpClient();
                using var response = await http.SendAsync(request, TestContext.Current.CancellationToken);
                return response.StatusCode;
            }
        }

        private static HttpRequestMessage Request(WebApplication application, string caller = DevelopmentCallers.Person)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(application.Urls.First()), "v1/me/tenants"));
            client::AtlasLedger.Model.Ledger.AddContractHeaders(request.Headers);
            request.Headers.Add(DevelopmentCallers.Header, caller);
            return request;
        }

        private static async Task<WebApplication> StartAsync(string environment)
        {
            var application = AtlasLedgerServer.Build(
                [
                    "--environment", environment,
                    "--urls", "http://127.0.0.1:0",
                    "--ConnectionStrings:Ledger=",
                    "--Services:StartOn=",
                    "--Logging:LogLevel:Default=None",
                    "--Logging:LogLevel:Bellerophon.Runtime=None",
                    $"--IdentityProvider:Authority={Authority}",
                    "--IdentityProvider:Audiences:0=00000000-0000-0000-0000-0000000000a1",
                ],
                _ => { });
            await application.StartAsync(TestContext.Current.CancellationToken);
            return application;
        }

        private static Guid AddTenant(WebApplication application, params string[] people)
        {
            var partition = application.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(Guid.NewGuid());
            using var transaction = partition.BeginTransaction();
            foreach (var person in people)
            {
                transaction.InsertUser(new Primary.User { UserId = Guid.NewGuid(), IdentityIssuer = Authority, IdentitySubject = person });
            }

            transaction.Commit();
            return partition.TenantId;
        }
    }
}
