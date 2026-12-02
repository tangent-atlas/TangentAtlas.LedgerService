// <copyright file="CancelRequestedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>A request to cancel an order, or one of its broker orders.</summary>
    public sealed record CancelRequestedEvent : OrderEvent
    {
        /// <summary>Gets the broker order, or null for all of the order's.</summary>
        public Guid? BrokerOrderId { get; init; }
    }
}
