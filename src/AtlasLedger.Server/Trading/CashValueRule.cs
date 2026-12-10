// <copyright file="CashValueRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>Values a holding of cash: its quantity, in its own currency.</summary>
    [Name("Trading.CashValue")]
    public sealed class CashValueRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PositionState position = default!;

            this.When()
                .Match(() => position, candidate => candidate.Quantity != 0m, candidate => candidate.AssetType == AssetType.Cash);

            this.Then()
                .Yield(_ => new PositionValue(position.AccountId, position.AssetId, position.QuoteCurrency, position.Quantity, Valuation.MarketValue(position.Quantity, position.QuantityFactor, 1m, position.PriceFactor, 1m)));
        }
    }
}
