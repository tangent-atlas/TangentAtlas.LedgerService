// <copyright file="CurrencyRateRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A rate between two currencies: the latest price of one in the other, from the price table (a currency in itself is
    /// 1, from the initial prices; between currencies, from the feed).  Nothing is inverted or chained: a rate is used only
    /// as published.  Zero is a rate: Play Money and the dollar are 0 both ways, so neither appears in the other's values.
    /// </summary>
    [Name("Holdings.CurrencyRate")]
    public sealed class CurrencyRateRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PriceFact price = default!;

            this.When()
                .Match(() => price, candidate => candidate.Scheme == SymbolScheme.Currency, candidate => candidate.Last >= 0m);
            this.Then()
                .Yield(_ => new CurrencyRate(price.Code, price.Currency, price.Last));
        }
    }
}
