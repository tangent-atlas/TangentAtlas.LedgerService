// <copyright file="PositionValueRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>Values a holding of a security in its own currency, at its latest price.  A holding with no price has no value.</summary>
    [Name("Trading.PositionValue")]
    public sealed class PositionValueRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PositionState position = default!;
            EffectivePrice price = default!;

            this.When()
                .Match(() => position, candidate => candidate.Quantity != 0m, candidate => candidate.AssetType != AssetType.Cash)
                .Match(() => price, candidate => candidate.AssetId == position.AssetId);

            this.Then()
                .Yield(_ => new PositionValue(position.AccountId, position.AssetId, position.QuoteCurrency, position.Quantity, Valuation.MarketValue(position.Quantity, position.QuantityFactor, price.Price, position.PriceFactor, 1m)));
        }
    }
}
