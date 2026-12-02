// <copyright file="TargetsClearRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Clears the alert when the targets can be reached again, or when what can't be reached has changed (the raise rule
    /// then raises it again in its new words).
    /// </summary>
    [Name("ModelTargets.Clear")]
    public sealed class TargetsClearRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AlertFact alert = default!;
            IEnumerable<PoolPlan> plans = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => alert, candidate => candidate.Rule == TargetsRaiseRule.AlertRule)
                .Query(() => plans, query => query.Match<PoolPlan>(item => item.PortfolioId == alert.NodeId).Collect())
                .Having(() => plans.FirstOrDefault() == null || string.Join(" ", plans.First().Flags) != alert.Detail);   // the particulars: the message is one plain sentence
            this.Then()
                .Do(_ => ComplianceRules.ClearAlert(actions, alert));
        }
    }
}
