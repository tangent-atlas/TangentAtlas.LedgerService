// <copyright file="CurrencyRate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    /// <summary>
    /// The price of one unit of a currency in another: what turns a value in an asset's quote currency into its account's
    /// currency.  A currency in itself is 1, from the initial prices; between currencies, from the feed.  Derived state:
    /// never persisted.
    /// </summary>
    /// <param name="FromCurrency">The currency priced.</param>
    /// <param name="ToCurrency">The currency its price is in.</param>
    /// <param name="Rate">The price of one unit of <paramref name="FromCurrency"/> in <paramref name="ToCurrency"/>.</param>
    public sealed record CurrencyRate(string FromCurrency, string ToCurrency, decimal Rate);
}
