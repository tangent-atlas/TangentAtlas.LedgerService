// <copyright file="OrderType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How a broker order is to be priced.
    /// </summary>
    public enum OrderType
    {
        /// <summary>At the market's price.</summary>
        Market,

        /// <summary>At the limit price or better.</summary>
        Limit,

        /// <summary>
        /// At the market's closing price (market on close): what the 3:45 pm rebalance sends, so every account trades at the
        /// close its model's targets were set against.
        /// </summary>
        MarketOnClose,
    }
}
