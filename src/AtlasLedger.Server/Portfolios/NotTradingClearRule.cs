// <copyright file="NotTradingClearRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System.Collections.Generic;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Clears the alert once the portfolio's model trades, or the reason has changed (the raise rule then raises it again).
    /// </summary>
    [Name("ModelNotTrading.Clear")]
    public sealed class NotTradingClearRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AlertFact alert = default!;
            IEnumerable<PortfolioFact> portfolios = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<ModelFact> models = default!;
            IEnumerable<Governance> governances = default!;
            string? reason = default;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => alert, candidate => candidate.Rule == PortfolioRules.NotTradingRule)
                .Query(() => portfolios, query => query.Match<PortfolioFact>(item => item.PortfolioId == alert.NodeId).Collect())
                .Query(() => nodes, query => query.Match<NodeFact>(item => item.NodeId == alert.NodeId).Collect())
                .Query(() => models, query => query.Match<ModelFact>().Collect())
                .Query(() => governances, query => query.Match<Governance>(item => item.GoverningPortfolioId == alert.NodeId).Collect())
                .Let(() => reason, () => PortfolioRules.WhyNotTrading(alert.NodeId, portfolios, nodes, models, governances))
                .Having(() => reason != alert.Detail);   // the particulars: the message is the same plain sentence for every reason
            this.Then()
                .Do(_ => ComplianceRules.ClearAlert(actions, alert));
        }
    }
}
