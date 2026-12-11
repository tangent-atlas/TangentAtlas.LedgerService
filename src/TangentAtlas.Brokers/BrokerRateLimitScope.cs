// <copyright file="BrokerRateLimitScope.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>Who a broker's rate limit is counted for.</summary>
    public enum BrokerRateLimitScope
    {
        /// <summary>Not published.</summary>
        Unknown = 0,

        /// <summary>Each customer's connection has its own allowance.</summary>
        PerCustomer = 1,

        /// <summary>One allowance for all our customers together: it caps how many households trade at the close.</summary>
        PerApplication = 2,
    }
}
