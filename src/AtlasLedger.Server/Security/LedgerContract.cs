// <copyright file="LedgerContract.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Security
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.AspNetCore.Builder;
    using Microsoft.AspNetCore.Http;

    /// <summary>
    /// The ledger's policy on the model contract (founder, December 11, 2026; decisions addendum 10).  Bellerophon provides the
    /// model's version and fingerprint and the headers that carry them; how strictly to compare them is ours.  A client built
    /// from this model is accepted for everything.  A client built from an earlier release listed in
    /// <see cref="AcceptedReleases"/> (the same major version, a lower minor) is accepted for reads only: its pages and its
    /// sync work, and a write is refused with 426 until it is upgraded, because it doesn't know the newer columns and a write
    /// from it could clear them.  Anything else is refused with 426.  A request without the headers (a browser, a health
    /// probe) is left to authentication, as before.
    /// </summary>
    public static class LedgerContract
    {
        /// <summary>
        /// This model's version and the fingerprint recorded for it.  A schema change is a version change (founder, December 11,
        /// 2026): minor for an additive change, major for a breaking one.  A test fails when the schema changes and the version
        /// doesn't; while a version is unreleased, its fingerprint may be recorded again instead.  The client package's third
        /// number (1.3.0, 1.3.1) is a build and has no part in the contract.
        /// </summary>
        public static readonly (string Version, string Fingerprint) ThisRelease = ("1.4", "199840bcb4a6675ea75254a94c9c64f5");

        /// <summary>
        /// The earlier releases accepted for reads, by version, with each one's fingerprint.  A release is listed only after
        /// checking that every change from it to this model is additive for what its clients read: a new table, a new nullable
        /// column, a new enumeration member they never receive (enumerations travel as names, and a name a client doesn't know
        /// fails its read).  When a minor version is released, the one before it is added here.
        /// </summary>
        /// <remarks>
        /// 1.2, in production since December 9, 2026 (checked December 11): 1.3 adds the tables OpenAllocation, PortfolioRun and
        /// TradeAllocation (which the 1.2 website doesn't sync), the column Model.RebalanceDay (nullable), and the members
        /// EventSource.Customer and EventType.AllocationCleared, which appear only in Event rows, which the 1.2 website doesn't
        /// sync.  The endpoints it reads directly (securities, market history, rankings, me) answer as they did.
        /// 1.3, in production since December 13, 2026 (checked December 15): 1.4 adds the member ModelKind.Manual, which a 1.3
        /// website would fail to read in a Model row; only a 1.4 website writes one (Commit Changes in Manual), and a 1.3 one may
        /// not write, so none exists while a 1.3 website reads.
        /// </remarks>
        public static readonly IReadOnlyDictionary<string, string> AcceptedReleases = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["1.2"] = "d76d69439b5fbecb0a92627901cb399b",
            ["1.3"] = "a60c3afbabb725e7612d478cefb191b5",
        };

        /// <summary>What the contract allows a request.</summary>
        public enum Answer
        {
            /// <summary>Everything: the client is built from this model, or sent no contract.</summary>
            Allowed,

            /// <summary>Reads only: the client is built from an earlier release accepted for reads.</summary>
            ReadOnly,

            /// <summary>Nothing: answered 426.</summary>
            Refused,
        }

        /// <summary>What the contract allows a client.</summary>
        /// <param name="version">The client's model version; null if it sent none.</param>
        /// <param name="fingerprint">The client's model fingerprint; null if it sent none.</param>
        /// <param name="accepted">The earlier releases accepted for reads.</param>
        /// <returns>The answer.</returns>
        public static Answer Of(string? version, string? fingerprint, IReadOnlyDictionary<string, string> accepted)
        {
            ArgumentNullException.ThrowIfNull(accepted);
            if (version is null && fingerprint is null)
            {
                return Answer.Allowed;
            }

            if (version == Ledger.Version && fingerprint == Ledger.Fingerprint)
            {
                return Answer.Allowed;
            }

            return version is not null && accepted.TryGetValue(version, out var known) && known == fingerprint && IsEarlierMinor(version, Ledger.Version)
                ? Answer.ReadOnly
                : Answer.Refused;
        }

        /// <summary>Whether a version is an earlier minor version of the same major version as another.</summary>
        /// <param name="version">The version, <c>major.minor</c>.</param>
        /// <param name="current">The version it is compared with: this model's.</param>
        /// <returns>True when it is.</returns>
        public static bool IsEarlierMinor(string version, string current) =>
            Parse(version) is { } earlier && Parse(current) is { } now && earlier.Major == now.Major && earlier.Minor < now.Minor;

        /// <summary>Applies the policy to every request, in place of the generated exact match.</summary>
        /// <param name="application">The application.</param>
        /// <returns>The same application, for chaining.</returns>
        public static IApplicationBuilder UseLedgerContractPolicy(this IApplicationBuilder application) =>
            application.Use(next => context => Check(context, next, AcceptedReleases));

        /// <summary>Lets a request through, or answers 426, by the policy.</summary>
        /// <param name="context">The request.</param>
        /// <param name="next">What answers it when it is let through.</param>
        /// <param name="accepted">The earlier releases accepted for reads.</param>
        /// <returns>The work of answering it.</returns>
        public static Task Check(HttpContext context, RequestDelegate next, IReadOnlyDictionary<string, string> accepted)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(next);
            var headers = context.Request.Headers;
            var version = headers.TryGetValue(Ledger.VersionHeader, out var sentVersion) ? sentVersion.ToString() : null;
            var fingerprint = headers.TryGetValue(Ledger.FingerprintHeader, out var sentFingerprint) ? sentFingerprint.ToString() : null;
            var answer = Of(version, fingerprint, accepted);
            if (answer == Answer.Allowed || (answer == Answer.ReadOnly && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))))
            {
                return next(context);
            }

            context.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
            context.Response.Headers[Ledger.VersionHeader] = Ledger.Version;
            context.Response.Headers[Ledger.FingerprintHeader] = Ledger.Fingerprint;
            return Task.CompletedTask;
        }

        private static (int Major, int Minor)? Parse(string version) =>
            version.Split('.') is [var major, var minor] && int.TryParse(major, out var first) && int.TryParse(minor, out var second) ? (first, second) : null;
    }
}
