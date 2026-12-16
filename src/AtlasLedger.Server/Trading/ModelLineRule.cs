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
    /// A line of a model: one per Weight row, in the security's currency, for every kind of model.  The customer writes a
    /// fixed-weights model's rows; the ledger writes a personal index's from its members (IndexModelWeightsRule).  A Manual
    /// model has none: it is never traded, and a held security a model doesn't name would be sold.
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
                .Match(() => model, candidate => candidate.ModelId == portfolio.ModelId, candidate => candidate.ModelKind != ModelKind.Manual)
                .Match(() => weight, candidate => candidate.ModelId == model.ModelId)
                .Match(() => asset, candidate => candidate.AssetId == weight.AssetId);

            this.Then()
                .Yield(_ => new ModelLine(portfolio.PortfolioId, model.ModelId, asset.AssetId, asset.QuoteCurrency, weight.Fraction, asset.AssetType == AssetType.Cash, model.ModelKind == ModelKind.ConstantWeightIndex || model.ModelKind == ModelKind.IndexWeightIndex));
        }
    }
}
