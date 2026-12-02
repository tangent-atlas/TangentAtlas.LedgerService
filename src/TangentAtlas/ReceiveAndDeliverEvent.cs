// <copyright file="ReceiveAndDeliverEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>Securities in or out without a trade: transfers in kind, splits, corporate actions.</summary>
    public sealed record ReceiveAndDeliverEvent : AccountActivityEvent
    {
        /// <summary>Gets why.</summary>
        public required DeliveryReason Reason { get; init; }
    }
}
