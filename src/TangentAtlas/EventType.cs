// <copyright file="EventType.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of event in the log.  Each has a fixed code, stored as a number in the Event table's EventType: never
    /// renumber, never reuse.  A new kind gets a new code; a changed payload gets a new version of the same kind.
    /// </summary>
    public enum EventType
    {
        /// <summary>Holdings as first known (<see cref="OpeningBalanceEvent"/>).</summary>
        OpeningBalance = 100,

        /// <summary>Cash in or out of an account (<see cref="CashMovementEvent"/>).</summary>
        CashMovement = 101,

        /// <summary>A booked execution (<see cref="TradeEvent"/>).</summary>
        Trade = 102,

        /// <summary>A dividend, interest or distribution (<see cref="IncomeEvent"/>).</summary>
        Income = 103,

        /// <summary>A fee charged to an account (<see cref="FeeEvent"/>).</summary>
        Fee = 104,

        /// <summary>Securities in or out without a trade (<see cref="ReceiveAndDeliverEvent"/>).</summary>
        ReceiveAndDeliver = 105,

        /// <summary>A movement between two of the tenant's accounts (<see cref="JournalEvent"/>).</summary>
        Journal = 106,

        /// <summary>A permanent change made by hand (<see cref="AdjustmentEvent"/>).</summary>
        Adjustment = 107,

        /// <summary>A temporary setting of holdings (<see cref="PositionOverrideEvent"/>).</summary>
        PositionOverride = 108,

        /// <summary>What an earlier event should have been (<see cref="CorrectionEvent"/>).</summary>
        Correction = 190,

        /// <summary>An order (<see cref="OrderPlacedEvent"/>).</summary>
        OrderPlaced = 200,

        /// <summary>An order that replaces another (<see cref="OrderReplacedEvent"/>).</summary>
        OrderReplaced = 201,

        /// <summary>A request to cancel (<see cref="CancelRequestedEvent"/>).</summary>
        CancelRequested = 202,

        /// <summary>Part of an order sent to a broker account (<see cref="BrokerOrderSentEvent"/>).</summary>
        BrokerOrderSent = 203,

        /// <summary>The broker accepted a broker order (<see cref="OrderAcceptedEvent"/>).</summary>
        OrderAccepted = 210,

        /// <summary>A fill (<see cref="ExecutionReportedEvent"/>).</summary>
        ExecutionReported = 211,

        /// <summary>The broker cancelled a broker order (<see cref="OrderCancelledEvent"/>).</summary>
        OrderCancelled = 212,

        /// <summary>The broker (or our router) refused a broker order (<see cref="OrderRejectedEvent"/>).</summary>
        OrderRejected = 213,

        /// <summary>A broker order expired (<see cref="OrderExpiredEvent"/>).</summary>
        OrderExpired = 214,

        /// <summary>A portfolio or account moved to another parent in the household's tree (<see cref="NodeMovedEvent"/>).</summary>
        NodeMoved = 300,

        /// <summary>A failed trade was cleared, its stored allocation discarded (<see cref="AllocationClearedEvent"/>).</summary>
        AllocationCleared = 400,
    }
}
