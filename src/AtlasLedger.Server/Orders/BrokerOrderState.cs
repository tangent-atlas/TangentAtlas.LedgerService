// <copyright file="BrokerOrderState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;

    /// <summary>A broker order's state.</summary>
    /// <param name="BrokerOrderId">The broker order.</param>
    /// <param name="AccountId">The account it trades.</param>
    /// <param name="Status">Where it stands.</param>
    /// <param name="Legs">Its legs.</param>
    /// <param name="Fees">The fees reported, as one amount.</param>
    public sealed record BrokerOrderState(Guid BrokerOrderId, Guid AccountId, BrokerOrderStatus Status, IReadOnlyList<BrokerLegState> Legs, decimal Fees)
    {
        /// <summary>Gets a value indicating whether it is still working.</summary>
        public bool IsOpen => this.Status is BrokerOrderStatus.Pending or BrokerOrderStatus.Working or BrokerOrderStatus.PartiallyFilled;
    }
}
