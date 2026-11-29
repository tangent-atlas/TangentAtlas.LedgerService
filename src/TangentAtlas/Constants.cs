// <copyright file="Constants.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The schemes of the Symbol table: the systems of names a node can be known by.
    /// </summary>
    public static class SymbolScheme
    {
        /// <summary>A custodian's account number, on an account.</summary>
        public const string Custodian = "Custodian";

        /// <summary>An exchange ticker, on an asset; the market feed prices assets by it.</summary>
        public const string Ticker = "Ticker";

        /// <summary>A CUSIP, the nine-character identifier of a US or Canadian security.</summary>
        public const string Cusip = "Cusip";

        /// <summary>An ISO 4217 currency code, on a cash asset.</summary>
        public const string Currency = "Currency";
    }

    /// <summary>
    /// ISO 4217 currency codes.
    /// </summary>
    public static class CurrencyCode
    {
        /// <summary>The US dollar.</summary>
        public const string UnitedStatesDollar = "USD";

        /// <summary>The Canadian dollar.</summary>
        public const string CanadianDollar = "CAD";

        /// <summary>The pound sterling.</summary>
        public const string PoundSterling = "GBP";

        /// <summary>The euro.</summary>
        public const string Euro = "EUR";

        /// <summary>
        /// Play Money: a currency like any other, used at the Play Money broker.  No conversion route joins it to real money:
        /// its rate to and from the dollar is 0, so it never appears in a dollar value, nor a dollar in a Play Money one.
        /// </summary>
        public const string PlayMoney = "PMD";

        /// <summary>The currency of a name that isn't a security or a currency (an account's number at its institution).</summary>
        public const string None = "";
    }

    /// <summary>
    /// The Play Money broker: the one place Play Money differs from real money.  It lists every security again in Play Money
    /// (PMD|SPY beside USD|SPY) and quotes it at the real security's price, one for one: ticks, closes, dividends and fills.
    /// </summary>
    public static class PlayMoneyMarket
    {
        /// <summary>The currency whose prices Play Money's listings mirror.</summary>
        public const string Mirrors = CurrencyCode.UnitedStatesDollar;

        /// <summary>The currency a price in <see cref="CurrencyCode.PlayMoney"/> mirrors, or null for any other currency.</summary>
        public static string? MirroredCurrency(string currency) =>
            string.Equals(currency, CurrencyCode.PlayMoney, System.StringComparison.OrdinalIgnoreCase) ? Mirrors : null;
    }

    /// <summary>
    /// The usual factors of market value (quantity × QuantityFactor × price × PriceFactor).
    /// </summary>
    public static class ValueFactor
    {
        /// <summary>One: a share, a fund unit, a unit of currency, a coin.</summary>
        public const decimal One = 1m;

        /// <summary>The shares one US equity option contract stands for.</summary>
        public const decimal EquityOptionContract = 100m;

        /// <summary>A price quoted per 100 of face value (bonds), or in cents.</summary>
        public const decimal PerHundred = 0.01m;
    }
}
