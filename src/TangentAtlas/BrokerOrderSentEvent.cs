// <copyright file="BrokerOrderSentEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>Part of an order, as sent to one broker account.  Its key is the identity the broker is given.</summary>
    public sealed record BrokerOrderSentEvent : OrderEvent
    {
        /// <summary>Gets the broker order.</summary>
        public required Guid BrokerOrderId { get; init; }

        /// <summary>Gets the account it trades.</summary>
        public required Guid AccountId { get; init; }

        /// <summary>Gets its legs.</summary>
        public required IReadOnlyList<BrokerLeg> Legs { get; init; }

        /// <summary>Gets its type.</summary>
        public required OrderType OrderType { get; init; }

        /// <summary>Gets its limit price, for a limit order.</summary>
        public decimal? LimitPrice { get; init; }

        /// <summary>Gets its stop price, for a stop order.</summary>
        public decimal? StopPrice { get; init; }

        /// <summary>Gets how long it lasts.</summary>
        public required TimeInForce TimeInForce { get; init; }
    }
}
