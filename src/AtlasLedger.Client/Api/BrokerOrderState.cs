// <copyright file="BrokerOrderState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;

    /// <summary>A broker order's state.</summary>
    /// <param name="BrokerOrderId">The broker order.</param>
    /// <param name="AccountId">The account it trades.</param>
    /// <param name="Status">Pending, Working, PartiallyFilled, Filled, Cancelled, Rejected or Expired.</param>
    /// <param name="Legs">Its legs.</param>
    /// <param name="Fees">The fees reported.</param>
    /// <param name="IsOpen">Whether it is still working.</param>
    public sealed record BrokerOrderState(Guid BrokerOrderId, Guid AccountId, string Status, IReadOnlyList<BrokerLegState> Legs, decimal Fees, bool IsOpen);
}
