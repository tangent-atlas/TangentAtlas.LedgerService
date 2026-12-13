// <copyright file="LedgerContractTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Microsoft.AspNetCore.Http;
    using server::AtlasLedger.Model;
    using server::AtlasLedger.Server.Security;
    using Xunit;

    /// <summary>
    /// The ledger's own policy on the model contract (founder, December 11, 2026): a schema change is a version change; its
    /// own version for everything; an earlier release it lists, of the same major version, for reads only; anything else
    /// refused with 426.
    /// </summary>
    public sealed class LedgerContractTests
    {
        private const string Earlier = "1.2";

        private const string EarlierFingerprint = "0123456789abcdef0123456789abcdef";

        private static readonly Dictionary<string, string> Accepted = new() { [Earlier] = EarlierFingerprint };

        [Fact]
        public void ASchemaChangeIsAVersionChange()
        {
            // If this fails, the schema changed: raise the model's version (minor for an additive change, major for a breaking
            // one) and record it in LedgerContract.ThisRelease, adding the release before it to AcceptedReleases once its change
            // is checked.  If this version is unreleased, record its new fingerprint instead.
            var built = (Ledger.Version, Ledger.Fingerprint);
            Assert.Equal(LedgerContract.ThisRelease, built);
        }

        [Fact]
        public void ThisModelIsAllowedAnEarlierReleaseListedMayReadAndAnythingElseIsRefused()
        {
            Assert.Equal(LedgerContract.Answer.Allowed, LedgerContract.Of(Ledger.Version, Ledger.Fingerprint, Accepted));
            Assert.Equal(LedgerContract.Answer.Allowed, LedgerContract.Of(null, null, Accepted));   // no contract: left to authentication
            Assert.Equal(LedgerContract.Answer.ReadOnly, LedgerContract.Of(Earlier, EarlierFingerprint, Accepted));

            // A listed version with another fingerprint is not that release; an unlisted one, or this version with another
            // fingerprint, is another model.
            Assert.Equal(LedgerContract.Answer.Refused, LedgerContract.Of(Earlier, Ledger.Fingerprint, Accepted));
            Assert.Equal(LedgerContract.Answer.Refused, LedgerContract.Of("1.1", EarlierFingerprint, Accepted));
            Assert.Equal(LedgerContract.Answer.Refused, LedgerContract.Of(Ledger.Version, EarlierFingerprint, Accepted));
        }

        [Fact]
        public void OnlyAnEarlierMinorOfTheSameMajorCanBeAccepted()
        {
            Assert.True(LedgerContract.IsEarlierMinor("1.2", "1.3"));
            Assert.False(LedgerContract.IsEarlierMinor("1.3", "1.3"));
            Assert.False(LedgerContract.IsEarlierMinor("1.4", "1.3"));
            Assert.False(LedgerContract.IsEarlierMinor("0.9", "1.3"));
            Assert.False(LedgerContract.IsEarlierMinor("1", "1.3"));

            // Even if listed, a newer or other-major release is refused.
            Assert.Equal(LedgerContract.Answer.Refused, LedgerContract.Of("2.0", "f", new Dictionary<string, string> { ["2.0"] = "f" }));
        }

        [Fact]
        public void EveryReleaseListedIsAnEarlierMinorWithItsOwnFingerprint()
        {
            Assert.All(LedgerContract.AcceptedReleases, release =>
            {
                Assert.True(LedgerContract.IsEarlierMinor(release.Key, Ledger.Version), $"{release.Key} is not an earlier minor of {Ledger.Version}.");
                Assert.NotEqual(Ledger.Fingerprint, release.Value);
            });
        }

        [Fact]
        public void TheProductionWebsiteAt12MayRead()
        {
            Assert.Equal(LedgerContract.Answer.ReadOnly, LedgerContract.Of("1.2", "d76d69439b5fbecb0a92627901cb399b", LedgerContract.AcceptedReleases));
        }

        [Theory]
        [InlineData("GET", StatusCodes.Status200OK)]
        [InlineData("HEAD", StatusCodes.Status200OK)]
        [InlineData("POST", StatusCodes.Status426UpgradeRequired)]
        [InlineData("PUT", StatusCodes.Status426UpgradeRequired)]
        [InlineData("DELETE", StatusCodes.Status426UpgradeRequired)]
        public async Task AnEarlierReleaseMayReadButEveryWriteIsRefusedUntilItIsUpgraded(string method, int status)
        {
            var context = new DefaultHttpContext();
            context.Request.Method = method;
            context.Request.Headers[Ledger.VersionHeader] = Earlier;
            context.Request.Headers[Ledger.FingerprintHeader] = EarlierFingerprint;
            await LedgerContract.Check(context, Answer, Accepted);

            Assert.Equal(status, context.Response.StatusCode);
            if (status == StatusCodes.Status426UpgradeRequired)
            {
                Assert.Equal(Ledger.Version, context.Response.Headers[Ledger.VersionHeader].ToString());   // the version to upgrade to
            }
        }

        private static Task Answer(HttpContext context)
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        }
    }
}
