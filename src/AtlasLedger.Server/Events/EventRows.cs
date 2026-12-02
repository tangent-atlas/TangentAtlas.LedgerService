// <copyright file="EventRows.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using System;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// Reads events from their rows, and writes them as rows.
    /// </summary>
    public static class EventRows
    {
        /// <summary>
        /// Reads an event from its row: its kind's type, with the row's columns as its envelope.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <returns>The event, or an <see cref="UnreadableEvent"/> saying why it can't be read.</returns>
        public static LedgerEvent Read(EventFact row)
        {
            ArgumentNullException.ThrowIfNull(row);
            return Read(new EventEnvelope(row.EventId, row.EventType, row.SchemaVersion, row.RowVersion, row.Source, row.SourceId, row.EffectiveTime, row.EnteredTime, row.SourceSequence, row.CorrelationId, row.CausationId), row.Payload);
        }

        /// <summary>
        /// Reads an event from its stored row.
        /// </summary>
        /// <param name="row">The row.</param>
        /// <returns>The event, or an <see cref="UnreadableEvent"/> saying why it can't be read.</returns>
        public static LedgerEvent Read(Event row)
        {
            ArgumentNullException.ThrowIfNull(row);
            return Read(new EventEnvelope(row.EventId, row.EventType, row.SchemaVersion, row.RowVersion, row.Source, row.SourceId, row.EffectiveTime, row.EnteredTime, row.SourceSequence, row.CorrelationId, row.CausationId), row.Payload);
        }

        /// <summary>
        /// Makes the row that stores an event.
        /// </summary>
        /// <param name="value">The event.</param>
        /// <param name="eventId">Its key.</param>
        /// <param name="source">Where it comes from.</param>
        /// <param name="sourceId">Its identity there.</param>
        /// <param name="time">When it happened (and, unless said otherwise, was recorded).</param>
        /// <param name="correlationId">What it belongs to.</param>
        /// <param name="causationId">What caused it.</param>
        /// <param name="enteredTime">When it was recorded, if later than it happened.</param>
        /// <param name="transactionId">The transaction it is written in.</param>
        /// <returns>The row.</returns>
        public static Event Row(LedgerEvent value, Guid eventId, EventSource source, string sourceId, DateTimeOffset time, Guid? correlationId = null, Guid? causationId = null, DateTimeOffset? enteredTime = null, Guid? transactionId = null) =>
            new Event
            {
                EventId = eventId,
                TransactionId = transactionId,
                EventType = EventCodec.TypeOf(value),
                SchemaVersion = EventCodec.CurrentVersion,
                Source = source,
                SourceId = sourceId,
                EffectiveTime = time,
                EnteredTime = enteredTime ?? time,
                CorrelationId = correlationId,
                CausationId = causationId,
                Payload = EventCodec.Encode(value),
            };

        private static LedgerEvent Read(EventEnvelope envelope, string payload)
        {
            try
            {
                return EventCodec.Decode(envelope, payload);
            }
            catch (FormatException exception)
            {
                return new UnreadableEvent(exception.Message) { Envelope = envelope };
            }
        }
    }
}
