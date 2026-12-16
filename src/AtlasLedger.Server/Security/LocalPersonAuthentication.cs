// <copyright file="LocalPersonAuthentication.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Security
{
    using System;
    using System.Linq;
    using System.Net;
    using System.Security.Claims;
    using System.Text.Encodings.Web;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Microsoft.AspNetCore.Authentication;
    using Microsoft.AspNetCore.Http;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;
    using Microsoft.Net.Http.Headers;

    /// <summary>
    /// Signs the website in on a developer's computer as the ledger's one person, without the identity provider (founder,
    /// December 15: the local development environment doesn't authenticate the user).
    /// </summary>
    /// <remarks>
    /// It is registered in the Development environment only, beside the identity provider's bearer tokens, which the programs
    /// go on using.  It answers a request that asks for it by header, carries no token, and comes from this computer to this
    /// computer (a page of another site can't: its requests name another host).  The person gets what their own token would
    /// give them and no more, so tenant membership is checked as ever.  With no person in the ledger, or several, nobody is
    /// signed in: it never guesses.
    /// </remarks>
    internal sealed partial class LocalPersonAuthentication : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        /// <summary>
        /// The scheme's name.
        /// </summary>
        public const string SchemeName = "LocalPerson";

        /// <summary>
        /// The name of the scheme that picks this one or the bearer token's, by the request.
        /// </summary>
        public const string SelectorName = "LocalPersonOrBearer";

        /// <summary>
        /// The caller the header names.
        /// </summary>
        public const string Caller = "person";

        private readonly Ledger ledger;

        /// <summary>
        /// Initializes a new instance of the <see cref="LocalPersonAuthentication"/> class.
        /// </summary>
        /// <param name="ledger">The ledger, for its one person.</param>
        /// <param name="options">The scheme's options.</param>
        /// <param name="logger">The logger factory.</param>
        /// <param name="encoder">The URL encoder.</param>
        public LocalPersonAuthentication(Ledger ledger, IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder)
        {
            this.ledger = ledger;
        }

        /// <summary>Whether a request asks to act as the ledger's one person: by the header, and with no token.</summary>
        /// <param name="request">The request.</param>
        /// <returns>True when it does.</returns>
        public static bool IsAsked(HttpRequest request)
        {
            ArgumentNullException.ThrowIfNull(request);
            return !request.Headers.ContainsKey(HeaderNames.Authorization)
                && string.Equals(request.Headers[DevelopmentAuthentication.CallerHeader].ToString(), Caller, StringComparison.Ordinal);
        }

        /// <summary>Whether a request came from this computer, to a name of this computer.</summary>
        /// <param name="remote">Where it came from.</param>
        /// <param name="host">The host it names.</param>
        /// <returns>True when both are this computer.</returns>
        public static bool IsLocal(IPAddress? remote, string host) =>
            remote is not null && IPAddress.IsLoopback(remote)
            && (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address)));

        /// <inheritdoc/>
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!IsLocal(this.Context.Connection.RemoteIpAddress, this.Request.Host.Host))
            {
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            var people = this.ledger.Partitions
                .Where(partition => !partition.IsFaulted)
                .SelectMany(PeopleOf)
                .Distinct()
                .Take(2)
                .ToArray();
            if (people.Length != 1)
            {
                LogNotOnePerson(this.Logger, people.Length == 0 ? "no person" : "more than one person");
                return Task.FromResult(AuthenticateResult.NoResult());
            }

            Claim[] claims = [new Claim("scp", "Ledger.Read Ledger.Write"), new Claim("iss", people[0].Issuer), new Claim("oid", people[0].Subject)];
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName)), SchemeName)));
        }

        private static (string Issuer, string Subject)[] PeopleOf(LedgerPartition partition)
        {
            lock (partition.SyncRoot)
            {
                return partition.Users.Select(user => (user.IdentityIssuer, user.IdentitySubject)).ToArray();
            }
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "The website asked to act as this ledger's one person, but it has {Found}: nobody is signed in.  Run the website with DevelopmentSignIn=false to sign in for real.")]
        private static partial void LogNotOnePerson(ILogger logger, string found);
    }
}
