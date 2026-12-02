// <copyright file="TargetsRaiseRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Raises an alert on a portfolio whose model has targets that can't be reached (<c>model-rules.md</c> rule 5): the
    /// reachable part is still traded.
    /// </summary>
    [Name("ModelTargets.Raise")]
    public sealed class TargetsRaiseRule : Rule
    {
        /// <summary>The alert's rule name.</summary>
        public const string AlertRule = "ModelTargetsUnreachable";

        /// <inheritdoc/>
        public override void Define()
        {
            PoolPlan plan = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => plan, candidate => candidate.Flags.Count > 0)
                .Not<AlertFact>(alert => alert.NodeId == plan.PortfolioId, alert => alert.Rule == AlertRule);
            this.Then()
                .Do(_ => ComplianceRules.RaiseAlert(actions, plan.PortfolioId, AlertRule, AlertSeverity.Warning, "Some of a model's targets can't be reached.", string.Join(" ", plan.Flags)));
        }
    }
}
