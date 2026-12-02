// <copyright file="TransactionMessage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A transaction: one or more events, committed or refused as a unit.  Its key is supplied by the client; sending it
    /// again is a no-op.
    /// </summary>
    public sealed record TransactionMessage
    {
        /// <summary>Gets its key.</summary>
        public required Guid TransactionId { get; init; }

        /// <summary>Gets its events, in order.</summary>
        public required IReadOnlyList<EventMessage> Events { get; init; }

        /// <summary>Gets its place in the log (its last event's), when read from it (never sent).</summary>
        public long? Sequence { get; init; }
    }
}
