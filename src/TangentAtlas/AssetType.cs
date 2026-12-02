// <copyright file="AssetType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of asset: the first level of the asset hierarchy. Each has an extension table holding what is particular to it.
    /// </summary>
    public enum AssetType
    {
        /// <summary>A currency.</summary>
        Cash,

        /// <summary>A share in a company.</summary>
        Equity,

        /// <summary>A share in a pooled vehicle.</summary>
        Fund,

        /// <summary>A bond or note.</summary>
        FixedIncome,

        /// <summary>The right to buy or sell an underlying asset at a set price.</summary>
        Option,

        /// <summary>An agreement to buy or sell an underlying asset at a set price on a set date.</summary>
        Future,

        /// <summary>A coin or token on a blockchain.</summary>
        Crypto,
    }
}
