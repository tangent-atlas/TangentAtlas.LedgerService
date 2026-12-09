// <copyright file="ThermostatRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// The share in stocks of each portfolio a personal index governs, measured again whenever its lines, its stocks' or
    /// reserve asset's history, its setting or the portfolio's reserve asset changes (once a day, when a close arrives; never
    /// on a tick).  Only a personal index has a thermostat; it is measured per portfolio, since each portfolio blends with its
    /// own reserve asset (Portfolio.ReserveAssetId; none is its broker's cash).
    /// </summary>
    [Name("Orders.Thermostat")]
    public sealed class ThermostatRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            ModelPool pool = default!;
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            IndexModelFact index = default!;
            IEnumerable<WeightFact> weights = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<SymbolFact> symbols = default!;
            IEnumerable<ClosingPriceFact> closes = default!;
            IEnumerable<DividendFact> dividends = default!;
            IEnumerable<SplitFact> splits = default!;
            this.When()
                .Match(() => pool)
                .Match(() => portfolio, candidate => candidate.PortfolioId == pool.PortfolioId)
                .Match(() => model, candidate => candidate.ModelId == pool.ModelId, candidate => candidate.ModelKind == ModelKind.ConstantWeightIndex || candidate.ModelKind == ModelKind.IndexWeightIndex)
                .Match(() => index, candidate => candidate.ModelId == model.ModelId)
                .Query(() => weights, query => query.Match<WeightFact>(item => item.ModelId == model.ModelId).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => symbols, query => query.Match<SymbolFact>().Collect())
                .Query(() => closes, query => query.Match<ClosingPriceFact>().Collect())
                .Query(() => dividends, query => query.Match<DividendFact>().Collect())
                .Query(() => splits, query => query.Match<SplitFact>().Collect());
            this.Then()
                .Yield(_ => CashShares.MeasureAll(index, pool.PortfolioId, portfolio.ReserveAssetId, weights, assets, symbols, closes, dividends, splits));
        }
    }
}
