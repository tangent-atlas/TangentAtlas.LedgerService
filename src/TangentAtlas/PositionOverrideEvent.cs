// <copyright file="PositionOverrideEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>Sets holdings (not changes them) until it expires: each item's quantity is the holding while in force.</summary>
    public sealed record PositionOverrideEvent : AccountActivityEvent
    {
        /// <summary>Gets when it stops applying, if ever.</summary>
        public DateTimeOffset? ExpiresTime { get; init; }

        /// <summary>Gets why.</summary>
        public string? Reason { get; init; }
    }
}
