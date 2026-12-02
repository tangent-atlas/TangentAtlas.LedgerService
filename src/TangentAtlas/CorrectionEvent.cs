// <copyright file="CorrectionEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>What an earlier event should have been: the earlier one no longer counts, and these items stand instead (none,
    /// to void it).  The earlier event is never changed.</summary>
    public sealed record CorrectionEvent : AccountActivityEvent
    {
        /// <summary>Gets the event it corrects.</summary>
        public required Guid Corrects { get; init; }

        /// <summary>Gets why.</summary>
        public string? Reason { get; init; }
    }
}
