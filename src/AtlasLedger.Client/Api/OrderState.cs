// <copyright file="OrderState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>An order's state.</summary>
    /// <param name="OrderId">The order.</param>
    /// <param name="ChainId">The first order of its replace chain.</param>
    /// <param name="Replaces">The order it replaced.</param>
    /// <param name="ReplacedBy">The order that replaced it.</param>
    /// <param name="Origin">What created it.</param>
    /// <param name="Link">How it is linked to other orders.</param>
    /// <param name="Status">New, Working, PartiallyFilled, Filled, Replaced or Cancelled.</param>
    /// <param name="IsCancelRequested">Whether a cancel was asked for.</param>
    /// <param name="Fees">Its fees.</param>
    /// <param name="Legs">Its legs.</param>
    /// <param name="BrokerOrders">Its broker orders.</param>
    /// <param name="IsWorking">Whether anything is working at a broker.</param>
    /// <param name="IsFinished">Whether it is filled, replaced or cancelled.</param>
    public sealed record OrderState(
        Guid OrderId,
        Guid ChainId,
        Guid? Replaces,
        Guid? ReplacedBy,
        OrderOrigin Origin,
        OrderLink? Link,
        string Status,
        bool IsCancelRequested,
        decimal Fees,
        IReadOnlyList<LegState> Legs,
        IReadOnlyList<BrokerOrderState> BrokerOrders,
        bool IsWorking,
        bool IsFinished);
}
