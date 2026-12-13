// <copyright file="CurrencyNotAtPrimaryBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Linq;
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>The model names securities in a currency the primary broker holds nothing in.</summary>
    [Name("Breach.CurrencyNotAtPrimaryBroker")]
    public sealed class CurrencyNotAtPrimaryBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PrimaryBroker primary = default!;
            IGrouping<string, ModelLine> currency = default!;
            this.When()
                .Match(() => primary)
                .Query(() => currency, query => query.Match<ModelLine>(line => line.PortfolioId == primary.PortfolioId).GroupBy(line => line.Currency))
                .Not<TradingAccount>(trading => trading.PortfolioId == primary.PortfolioId, trading => trading.Currency == currency.Key);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.CurrencyNotAtPrimaryBroker, currency.Key), primary.PortfolioId, AlertSeverity.Warning, $"Its {currency.Key} securities aren't traded.", $"Its model names securities in {currency.Key}, and its primary broker holds nothing in {currency.Key}."));
        }
    }
}
