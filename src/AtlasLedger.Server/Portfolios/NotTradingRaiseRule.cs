// <copyright file="NotTradingRaiseRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Portfolios
{
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Raises an alert on a portfolio whose model doesn't trade yet (<see cref="PortfolioRules.WhyNotTrading"/>).
    /// </summary>
    [Name("ModelNotTrading.Raise")]
    public sealed class NotTradingRaiseRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            IEnumerable<PortfolioFact> portfolios = default!;
            IEnumerable<NodeFact> nodes = default!;
            IEnumerable<ModelFact> models = default!;
            IEnumerable<Governance> governances = default!;
            string? reason = default;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);
            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Query(() => portfolios, query => query.Match<PortfolioFact>(item => item.PortfolioId == portfolio.PortfolioId).Collect())
                .Query(() => nodes, query => query.Match<NodeFact>(item => item.NodeId == portfolio.PortfolioId).Collect())
                .Query(() => models, query => query.Match<ModelFact>(item => item.ModelId == portfolio.ModelId).Collect())
                .Query(() => governances, query => query.Match<Governance>(item => item.GoverningPortfolioId == portfolio.PortfolioId).Collect())
                .Let(() => reason, () => PortfolioRules.WhyNotTrading(portfolio.PortfolioId, portfolios, nodes, models, governances))
                .Having(() => reason != null)
                .Not<AlertFact>(alert => alert.NodeId == portfolio.PortfolioId, alert => alert.Rule == PortfolioRules.NotTradingRule);
            this.Then()
                .Do(_ => ComplianceRules.RaiseAlert(actions, portfolio.PortfolioId, PortfolioRules.NotTradingRule, AlertSeverity.Warning, "A portfolio's model isn't trading.", reason!));
        }
    }
}
