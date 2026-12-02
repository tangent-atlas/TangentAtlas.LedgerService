// <copyright file="EquityType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of equity.
    /// </summary>
    public enum EquityType
    {
        /// <summary>Common stock.</summary>
        CommonStock,

        /// <summary>Preferred stock.</summary>
        PreferredStock,

        /// <summary>A warrant: the issuer's own option on its stock.</summary>
        Warrant,

        /// <summary>A right: a short-lived offer to buy new shares.</summary>
        Right,

        /// <summary>A depositary receipt: a foreign company's shares held by a bank and traded here.</summary>
        DepositaryReceipt,
    }
}
