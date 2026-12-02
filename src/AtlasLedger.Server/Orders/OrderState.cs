// <copyright file="OrderState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;

    /// <summary>An order's state, derived from its events.</summary>
    /// <param name="OrderId">The order.</param>
    /// <param name="ChainId">The first order of its replace chain.</param>
    /// <param name="Replaces">The order it replaced, if any.</param>
    /// <param name="ReplacedBy">The order that replaced it, if any.</param>
    /// <param name="Origin">What created it.</param>
    /// <param name="Link">How it is linked to other orders.</param>
    /// <param name="Status">Where it stands.</param>
    /// <param name="IsCancelRequested">Whether a cancel of it was asked for.</param>
    /// <param name="Fees">Its fees.</param>
    /// <param name="Legs">Its legs.</param>
    /// <param name="BrokerOrders">Its broker orders.</param>
    public sealed record OrderState(
        Guid OrderId,
        Guid ChainId,
        Guid? Replaces,
        Guid? ReplacedBy,
        OrderOrigin Origin,
        OrderLink? Link,
        OrderStatus Status,
        bool IsCancelRequested,
        decimal Fees,
        IReadOnlyList<LegState> Legs,
        IReadOnlyList<BrokerOrderState> BrokerOrders)
    {
        /// <summary>Gets a value indicating whether anything of it is working at a broker.</summary>
        public bool IsWorking => this.BrokerOrders.Any(brokerOrder => brokerOrder.IsOpen);

        /// <summary>Gets a value indicating whether it is finished: filled, replaced or cancelled.</summary>
        public bool IsFinished => this.Status is OrderStatus.Filled or OrderStatus.Replaced or OrderStatus.Cancelled;
    }
}
