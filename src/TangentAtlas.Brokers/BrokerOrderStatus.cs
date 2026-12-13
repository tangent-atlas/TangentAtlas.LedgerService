// <copyright file="BrokerOrderStatus.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>Where an order stands.</summary>
    public enum BrokerOrderStatus
    {
        /// <summary>Taken, and not yet working.</summary>
        Accepted = 0,

        /// <summary>Waiting to be filled.</summary>
        Working = 1,

        /// <summary>Filled in part; the rest is still working.</summary>
        PartlyFilled = 2,

        /// <summary>Filled.</summary>
        Filled = 3,

        /// <summary>A cancellation was asked for and isn't settled.</summary>
        CancelRequested = 4,

        /// <summary>Cancelled; any fills before it stand.</summary>
        Cancelled = 5,

        /// <summary>Refused by the broker.</summary>
        Rejected = 6,

        /// <summary>Ended unfilled with its duration.</summary>
        Expired = 7,
    }
}
