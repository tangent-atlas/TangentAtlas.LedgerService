// <copyright file="EventEnvelope.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// What every event carries besides its payload: the Event table's columns.
    /// </summary>
    /// <param name="EventId">Its key, supplied by its source.</param>
    /// <param name="Type">Its kind.</param>
    /// <param name="Version">Its payload's version.</param>
    /// <param name="Sequence">Its place in the log (its row version): each row written gets the next number, so this orders the
    /// log.  Commits themselves aren't recorded.</param>
    /// <param name="Source">Where it came from.</param>
    /// <param name="SourceId">Its identity there.</param>
    /// <param name="EffectiveTime">When it happened in the world.</param>
    /// <param name="EnteredTime">When it was recorded.</param>
    /// <param name="SourceSequence">Its order at its source, among events at the same time.</param>
    /// <param name="CorrelationId">What it belongs to (an order: the first of its replace chain).</param>
    /// <param name="CausationId">What caused it.</param>
    public sealed record EventEnvelope(
        Guid EventId,
        EventType Type,
        int Version,
        long Sequence,
        EventSource Source,
        string SourceId,
        DateTimeOffset EffectiveTime,
        DateTimeOffset EnteredTime,
        long? SourceSequence,
        Guid? CorrelationId,
        Guid? CausationId)
    {
        /// <summary>
        /// Gets an envelope for an event not read from the log.
        /// </summary>
        public static EventEnvelope None { get; } = new EventEnvelope(Guid.Empty, 0, 0, 0, EventSource.Operator, string.Empty, default, default, null, null, null);
    }
}
