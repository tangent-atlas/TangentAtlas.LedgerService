// <copyright file="BrokerOrder.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;
    using System.Collections.Generic;

    /// <summary>An order as the broker has it.</summary>
    /// <param name="OrderId">The broker's order ID.</param>
    /// <param name="ClientOrderId">Our ID for it, if the broker keeps one.</param>
    /// <param name="SecurityId">The broker's security ID.</param>
    /// <param name="Side">Which way it trades.</param>
    /// <param name="Quantity">The shares ordered.</param>
    /// <param name="Type">How it is priced.</param>
    /// <param name="Duration">How long it stands.</param>
    /// <param name="Status">Where it stands.</param>
    /// <param name="EnteredAt">When the broker took it.</param>
    /// <param name="Reason">Why it was rejected, or couldn't be cancelled, if it was.</param>
    /// <param name="Executions">Its fills.</param>
    public sealed record BrokerOrder(
        string OrderId,
        string? ClientOrderId,
        string SecurityId,
        BrokerSide Side,
        decimal Quantity,
        BrokerOrderType Type,
        BrokerDuration Duration,
        BrokerOrderStatus Status,
        DateTimeOffset EnteredAt,
        string? Reason,
        IReadOnlyList<BrokerExecution> Executions)
    {
        /// <summary>Gets the shares filled so far.</summary>
        public decimal FilledQuantity
        {
            get
            {
                var filled = 0m;
                foreach (var execution in this.Executions)
                {
                    filled += execution.Quantity;
                }

                return filled;
            }
        }
    }
}
