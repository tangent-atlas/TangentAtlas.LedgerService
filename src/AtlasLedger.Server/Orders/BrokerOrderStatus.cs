// <copyright file="BrokerOrderStatus.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    /// <summary>
    /// Where a broker order stands, from the broker's answers.
    /// </summary>
    public enum BrokerOrderStatus
    {
        /// <summary>Sent (or about to be), with no answer yet.</summary>
        Pending,

        /// <summary>Accepted, nothing filled.</summary>
        Working,

        /// <summary>Some filled, the rest still working.</summary>
        PartiallyFilled,

        /// <summary>Every leg filled.</summary>
        Filled,

        /// <summary>Cancelled: what filled stands.</summary>
        Cancelled,

        /// <summary>Refused by the broker or the router.</summary>
        Rejected,

        /// <summary>Expired.</summary>
        Expired,
    }
}
