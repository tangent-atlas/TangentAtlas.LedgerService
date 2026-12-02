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
    /// A volatility-target model's share invested, measured again whenever its weights, its holdings' history or the model
    /// changes (once a day, when a close arrives; never on a tick).
    /// </summary>
    [Name("Orders.Thermostat")]
    public sealed class ThermostatRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            ModelFact model = default!;
            IEnumerable<WeightFact> weights = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<SymbolFact> symbols = default!;
            IEnumerable<ClosingPriceFact> closes = default!;
            IEnumerable<DividendFact> dividends = default!;
            IEnumerable<SplitFact> splits = default!;
            this.When()
                .Match(() => model, candidate => candidate.ModelKind == ModelKind.FixedWeights, candidate => candidate.CashRule == CashRule.VolatilityTarget)
                .Query(() => weights, query => query.Match<WeightFact>(item => item.ModelId == model.ModelId).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => symbols, query => query.Match<SymbolFact>().Collect())
                .Query(() => closes, query => query.Match<ClosingPriceFact>().Collect())
                .Query(() => dividends, query => query.Match<DividendFact>().Collect())
                .Query(() => splits, query => query.Match<SplitFact>().Collect());
            this.Then()
                .Yield(_ => CashShares.MeasureAll(model, weights, assets, symbols, closes, dividends, splits));
        }
    }
}
