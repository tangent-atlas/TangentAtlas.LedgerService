// <copyright file="FactComparersTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System.Collections;
    using System.Reflection;
    using server::AtlasLedger.Server.Compliance;
    using Xunit;

    /// <summary>
    /// The compiled rules are shared by every tenant's engine, and NRules caches a comparer for each type of fact in a
    /// dictionary with no lock: it is full before the first session, so no two engines ever write to it at once.
    /// </summary>
    public sealed class FactComparersTests
    {
        [Fact]
        public void ASessionAddsNothingToWhatTheCompiledRulesShare()
        {
            const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            var rules = ComplianceRules.Compile();
            var comparer = rules.GetType().GetField("_factIdentityComparer", Instance)!.GetValue(rules)!;
            var shared = (IDictionary)comparer.GetType().GetField("_typedComparers", Instance)!.GetValue(comparer)!;
            var filled = shared.Count;

            rules.CreateSession().Fire(TestContext.Current.CancellationToken);

            Assert.NotEqual(0, filled);
            Assert.Equal(filled, shared.Count);
        }
    }
}
