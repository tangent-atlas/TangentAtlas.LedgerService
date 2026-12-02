// <copyright file="OrderStatus.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    /// <summary>
    /// Where an order stands.
    /// </summary>
    public enum OrderStatus
    {
        /// <summary>Nothing working at a broker, nothing filled.</summary>
        New,

        /// <summary>Working at a broker, nothing filled.</summary>
        Working,

        /// <summary>Some filled.</summary>
        PartiallyFilled,

        /// <summary>Every leg filled.</summary>
        Filled,

        /// <summary>Replaced by another order: what it filled stands, the rest is the replacement's.</summary>
        Replaced,

        /// <summary>Cancelled, with nothing left working: what it filled stands.</summary>
        Cancelled,
    }
}
