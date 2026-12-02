// <copyright file="InvalidPriceClearRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Compliance
{
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Clears the alert once the symbol's latest price is positive again.
    /// </summary>
    [Name("InvalidPrice.Clear")]
    public sealed class InvalidPriceClearRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            SymbolFact symbol = default!;
            PriceFact price = default!;
            AlertFact alert = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);

            this.When()
                .Match(() => symbol)
                .Match(() => price, candidate => candidate.Scheme == symbol.Scheme, candidate => candidate.Code == symbol.Code, candidate => candidate.Currency == symbol.Currency, candidate => candidate.Last > 0m)
                .Match(() => alert, candidate => candidate.NodeId == symbol.NodeId, candidate => candidate.Rule == ComplianceRules.InvalidPriceRuleFor(symbol.Scheme, symbol.Code));
            this.Then()
                .Do(_ => ComplianceRules.ClearAlert(actions, alert));
        }
    }
}
