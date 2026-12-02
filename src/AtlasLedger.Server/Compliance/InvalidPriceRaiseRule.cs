// <copyright file="InvalidPriceRaiseRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Raises an alert for a symbol whose latest price is not positive: its price in its own currency only.  A currency's
    /// price in another currency is an exchange rate, and 0 is a rate (Play Money and the dollar are 0 both ways).
    /// </summary>
    [Name("InvalidPrice.Raise")]
    public sealed class InvalidPriceRaiseRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            SymbolFact symbol = default!;
            PriceFact price = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);

            this.When()
                .Match(() => symbol)
                .Match(() => price, candidate => candidate.Scheme == symbol.Scheme, candidate => candidate.Code == symbol.Code, candidate => candidate.Currency == symbol.Currency, candidate => candidate.Last <= 0m)
                .Not<AlertFact>(alert => alert.NodeId == symbol.NodeId, alert => alert.Rule == ComplianceRules.InvalidPriceRuleFor(symbol.Scheme, symbol.Code));
            this.Then()
                .Do(_ => ComplianceRules.RaiseAlert(actions, symbol.NodeId, ComplianceRules.InvalidPriceRuleFor(symbol.Scheme, symbol.Code), AlertSeverity.Error, $"{symbol.Code} has no valid price.", $"The latest price received for {symbol.Code} is {price.Last}; holdings in it can't be valued or traded until a good price arrives."));
        }
    }
}
