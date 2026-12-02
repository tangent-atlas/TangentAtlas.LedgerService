// <copyright file="AdjustmentEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>A permanent change made by hand.</summary>
    public sealed record AdjustmentEvent : AccountActivityEvent
    {
        /// <summary>Gets why.</summary>
        public string? Reason { get; init; }
    }
}
