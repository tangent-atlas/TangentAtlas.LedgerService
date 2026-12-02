// <copyright file="PlayMoneyMarket.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The Play Money broker: the one place Play Money differs from real money.  It lists every security again in Play Money
    /// (PMD|SPY beside USD|SPY) and quotes it at the real security's price, one for one: ticks, closes, dividends and fills.
    /// </summary>
    public static class PlayMoneyMarket
    {
        /// <summary>The currency whose prices Play Money's listings mirror.</summary>
        public const string Mirrors = CurrencyCode.UnitedStatesDollar;

        /// <summary>The currency a price in <see cref="CurrencyCode.PlayMoney"/> mirrors, or null for any other currency.</summary>
        /// <param name="currency">The currency of a price.</param>
        /// <returns>The currency it mirrors, or null.</returns>
        public static string? MirroredCurrency(string currency) =>
            string.Equals(currency, CurrencyCode.PlayMoney, System.StringComparison.OrdinalIgnoreCase) ? Mirrors : null;
    }
}
