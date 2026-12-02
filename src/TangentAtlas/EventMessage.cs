// <copyright file="EventMessage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Text.Json;

    /// <summary>
    /// An event as it travels: the Event table's columns, and its payload as nested JSON (in the table, the payload is
    /// text).  The same shape in scripts, in requests, in streams and in exports.
    /// </summary>
    public sealed record EventMessage
    {
        /// <summary>Gets its key, supplied by its source.</summary>
        public required Guid EventId { get; init; }

        /// <summary>Gets its kind.</summary>
        public required EventType EventType { get; init; }

        /// <summary>Gets its payload's version.</summary>
        public int SchemaVersion { get; init; } = EventCodec.CurrentVersion;

        /// <summary>Gets where it came from.</summary>
        public required EventSource Source { get; init; }

        /// <summary>Gets its identity there: with <see cref="Source"/>, recorded once however often it is sent.</summary>
        public required string SourceId { get; init; }

        /// <summary>Gets its order at its source, among events at the same time.</summary>
        public long? SourceSequence { get; init; }

        /// <summary>Gets when it happened.</summary>
        public required DateTimeOffset EffectiveTime { get; init; }

        /// <summary>Gets when it was recorded at its source; when it happened, if not given.</summary>
        public DateTimeOffset? EnteredTime { get; init; }

        /// <summary>Gets what it belongs to (an order: the first of its replace chain).</summary>
        public Guid? CorrelationId { get; init; }

        /// <summary>Gets what caused it.</summary>
        public Guid? CausationId { get; init; }

        /// <summary>Gets its place in the log, when read from it (never sent).</summary>
        public long? Sequence { get; init; }

        /// <summary>Gets its kind's own fields.</summary>
        public required JsonElement Payload { get; init; }
    }
}
