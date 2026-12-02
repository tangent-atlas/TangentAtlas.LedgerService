// <copyright file="PriceSource.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Where an effective price came from.
    /// </summary>
    public enum PriceSource
    {
        /// <summary>The market's latest price.</summary>
        Market = 0,

        /// <summary>No market price yet: the price of the last purchase or sale.</summary>
        LastTrade = 1,
    }
}
