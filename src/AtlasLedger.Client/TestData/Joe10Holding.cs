// <copyright file="Joe10Holding.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    /// <summary>
    /// One holding of the Joe 10 at a close: its ticker, its weight in the stocks, and its closing price.
    /// </summary>
    /// <param name="Ticker">The ticker, as the price source spells it.</param>
    /// <param name="Weight">The holding's share of the stocks (the ten add to one).</param>
    /// <param name="Price">The closing price.</param>
    public sealed record Joe10Holding(string Ticker, decimal Weight, decimal Price);
}
