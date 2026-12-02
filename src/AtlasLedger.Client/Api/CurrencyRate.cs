// <copyright file="CurrencyRate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    /// <summary>
    /// The price of one unit of a currency in another.
    /// </summary>
    /// <param name="FromCurrency">The currency priced.</param>
    /// <param name="ToCurrency">The currency its price is in.</param>
    /// <param name="Rate">The price.</param>
    public sealed record CurrencyRate(string FromCurrency, string ToCurrency, decimal Rate);
}
