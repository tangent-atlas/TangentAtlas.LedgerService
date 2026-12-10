// <copyright file="AllocationClearedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// A failed trade cleared by the person or the operator: its stored allocation, both legs, is discarded, and the next run
    /// decides again from the holdings as they are.  The event's source says who cleared it (the customer or the operator)
    /// and its time when; a customer's clear also names the person.
    /// </summary>
    public sealed record AllocationClearedEvent : LedgerEvent
    {
        /// <summary>Gets the stored allocation.</summary>
        public required Guid TradeAllocationId { get; init; }

        /// <summary>Gets the person who cleared it, on the website (their user in the tenant); none from the operator.</summary>
        public Guid? UserId { get; init; }
    }
}
