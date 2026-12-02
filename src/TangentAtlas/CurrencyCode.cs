// <copyright file="CurrencyCode.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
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
}
