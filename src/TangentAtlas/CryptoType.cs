// <copyright file="CryptoType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of crypto asset.
    /// </summary>
    public enum CryptoType
    {
        /// <summary>A blockchain's own currency.</summary>
        Coin,

        /// <summary>A token issued on a blockchain.</summary>
        Token,

        /// <summary>A token whose value is tied to a currency.</summary>
        Stablecoin,
    }
}
