// <copyright file="NotTradingBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

    /// <summary>A portfolio's model keeps a fixed amount in cash, which doesn't trade yet.</summary>
    [Name("Breach.ModelNotTrading")]
    public sealed class NotTradingBreachRule : Rule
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
            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Query(() => portfolios, query => query.Match<PortfolioFact>(item => item.PortfolioId == portfolio.PortfolioId).Collect())
                .Query(() => nodes, query => query.Match<NodeFact>(item => item.NodeId == portfolio.PortfolioId).Collect())
                .Query(() => models, query => query.Match<ModelFact>(item => item.ModelId == portfolio.ModelId).Collect())
                .Query(() => governances, query => query.Match<Governance>(item => item.GoverningPortfolioId == portfolio.PortfolioId).Collect())
                .Having(() => !models.Any(model => model.ModelKind == ModelKind.Manual)) // Manual is never traded: nothing to warn of
                .Let(() => reason, () => PortfolioRules.WhyNotTrading(portfolio.PortfolioId, portfolios, nodes, models, governances))
                .Having(() => reason != null);
            this.Then()
                .Yield(_ => new Breach(PortfolioRules.NotTradingRule, portfolio.PortfolioId, AlertSeverity.Warning, "A portfolio's model isn't trading.", reason));
        }
    }
}
