// <copyright file="OrderSide.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Which way an order trades.
    /// </summary>
    public enum OrderSide
    {
        /// <summary>Buys the asset: the accounts receive it and give cash.</summary>
        Buy,

        /// <summary>Sells the asset: the accounts give it and receive cash.</summary>
        Sell,
    }
}
