// <copyright file="InvalidPriceBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Compliance;
    using NRules.Fluent.Dsl;

    /// <summary>The latest price of a security isn't positive.</summary>
    [Name("Breach.InvalidPrice")]
    public sealed class InvalidPriceBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            SymbolFact symbol = default!;
            PriceFact price = default!;
            this.When()
                .Match(() => symbol)
                .Match(() => price, candidate => candidate.Scheme == symbol.Scheme, candidate => candidate.Code == symbol.Code, candidate => candidate.Currency == symbol.Currency, candidate => candidate.Last <= 0m);
            this.Then()
                .Yield(_ => new Breach(ComplianceRules.InvalidPriceRuleFor(symbol.Scheme, symbol.Code), symbol.NodeId, AlertSeverity.Error, $"{symbol.Code} has no valid price.", $"The latest price received for {symbol.Code} is {price.Last}; holdings in it can't be valued or traded until a good price arrives."));
        }
    }
}
