// <copyright file="SymbolScheme.cs" company="Tangent Atlas">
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
}
