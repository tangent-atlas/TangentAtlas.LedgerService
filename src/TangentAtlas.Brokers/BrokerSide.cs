// <copyright file="BrokerSide.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>Which way an order trades.</summary>
    public enum BrokerSide
    {
        /// <summary>Buy.</summary>
        Buy = 0,

        /// <summary>Sell shares held.</summary>
        Sell = 1,

        /// <summary>Sell shares not held.  Named, and refused until needed.</summary>
        SellShort = 2,

        /// <summary>Buy back shares sold short.  Named, and refused until needed.</summary>
        BuyToCover = 3,
    }
}
