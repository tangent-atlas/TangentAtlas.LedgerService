// <copyright file="ExecutionReportedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>A fill of one leg of a broker order: only a confirmed fill.</summary>
    public sealed record ExecutionReportedEvent : BrokerAnswerEvent
    {
        /// <summary>Gets the broker's execution identity.</summary>
        public required string ExecutionId { get; init; }

        /// <summary>Gets the leg filled.</summary>
        public int LegId { get; init; } = 1;

        /// <summary>Gets how much filled.</summary>
        public required decimal Quantity { get; init; }

        /// <summary>Gets the price.</summary>
        public required decimal Price { get; init; }

        /// <summary>Gets the fees, as one amount.</summary>
        public decimal Fees { get; init; }
    }
}
