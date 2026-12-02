// <copyright file="TradeEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>A booked execution: the asset and the cash, and any fees as items of their own or inside the cash.</summary>
    public sealed record TradeEvent : AccountActivityEvent
    {
        /// <summary>Gets the order it executed, if ours.</summary>
        public Guid? OrderId { get; init; }

        /// <summary>Gets the broker's execution identity.</summary>
        public string? ExecutionId { get; init; }

        /// <inheritdoc/>
        [JsonIgnore]
        public override bool MustBalance => true;
    }
}
