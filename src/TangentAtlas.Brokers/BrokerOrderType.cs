// <copyright file="BrokerOrderType.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>How an order is priced.</summary>
    public enum BrokerOrderType
    {
        /// <summary>At the market's price now.</summary>
        Market = 0,

        /// <summary>At the day's closing price.</summary>
        MarketOnClose = 1,

        /// <summary>At a price or better.</summary>
        Limit = 2,

        /// <summary>At the market once a price is reached.</summary>
        Stop = 3,

        /// <summary>At a limit once a price is reached.</summary>
        StopLimit = 4,
    }
}
