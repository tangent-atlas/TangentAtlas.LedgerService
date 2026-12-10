// <copyright file="ModelLineRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A line of a model with explicit weights (target weights, or a list of the customer's own): one per weight row, in the
    /// security's currency.  A personal index's lines come from its members instead.
    /// </summary>
    [Name("Trading.ModelLine")]
    public sealed class ModelLineRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            WeightFact weight = default!;
            AssetFact asset = default!;

            this.When()
                .Match(() => portfolio, candidate => candidate.ModelId != null)
                .Match(() => model, candidate => candidate.ModelId == portfolio.ModelId, candidate => candidate.ModelKind == ModelKind.FixedWeights || candidate.ModelKind == ModelKind.CustomList)
                .Match(() => weight, candidate => candidate.ModelId == model.ModelId)
                .Match(() => asset, candidate => candidate.AssetId == weight.AssetId);

            this.Then()
                .Yield(_ => new ModelLine(portfolio.PortfolioId, model.ModelId, asset.AssetId, asset.QuoteCurrency, weight.Fraction, asset.AssetType == AssetType.Cash, false));
        }
    }
}
