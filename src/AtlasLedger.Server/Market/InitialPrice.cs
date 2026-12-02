// <copyright file="InitialPrice.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    /// <summary>
    /// A price the market feed doesn't supply, published from the server's initial prices: the price of one unit of the
    /// symbol, in units of the currency (a currency's price in itself is 1).
    /// </summary>
    /// <param name="Scheme">The symbol's scheme.</param>
    /// <param name="Code">The symbol's code.</param>
    /// <param name="Currency">The currency the price is in (ISO 4217).</param>
    /// <param name="Last">The price.</param>
    public sealed record InitialPrice(string Scheme, string Code, string Currency, decimal Last);
}
