// <copyright file="OrderEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>An event about an order.  Its correlation ID is the first order of its replace chain.</summary>
    public abstract record OrderEvent : LedgerEvent
    {
        /// <summary>Gets the order.</summary>
        public required Guid OrderId { get; init; }
    }
}
