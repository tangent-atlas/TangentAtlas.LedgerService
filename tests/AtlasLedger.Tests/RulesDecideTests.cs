// <copyright file="RulesDecideTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System.Linq;
    using NRules.Fluent;
    using server::AtlasLedger.Model.Primary;
    using server::AtlasLedger.Server.Compliance;
    using Xunit;

    /// <summary>
    /// Rules decide, the cycle writes (architecture, December 11, 2026): a rule yields what it decides, and the cycle writes
    /// what the rules settled on, read once they have fired.  No rule writes from its own action, which can fire on a state
    /// the cycle only passes through.  Bellerophon allows both; this is the ledger's own practice.
    /// </summary>
    public sealed class RulesDecideTests
    {
        [Fact]
        public void NoRuleWritesFromItsOwnAction()
        {
            var repository = new RuleRepository();
            repository.Load(spec => spec.From(typeof(ComplianceRules).Assembly));
            var writers = repository.GetRuleSets().SelectMany(set => set.Rules)
                .Where(rule => rule.DependencyGroup.Dependencies.Any(dependency => dependency.ServiceType == typeof(LedgerRuleActions)))
                .Select(rule => rule.Name)
                .ToArray();

            Assert.Empty(writers);
            Assert.Contains(repository.GetRuleSets().SelectMany(set => set.Rules), rule => rule.Name == "Trading.CompanyAssets");   // the rules were found
        }
    }
}
