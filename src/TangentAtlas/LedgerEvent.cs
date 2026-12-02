// <copyright file="LedgerEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// An event: its type's own fields (the payload, stored as JSON), with the envelope it was read with.
    /// </summary>
    public abstract record LedgerEvent
    {
        /// <summary>
        /// Gets the envelope: the base columns it was read with.  Not part of the payload.
        /// </summary>
        [JsonIgnore]
        public EventEnvelope Envelope { get; init; } = EventEnvelope.None;

        /// <summary>
        /// Gets the event's key.
        /// </summary>
        [JsonIgnore]
        public Guid EventId => this.Envelope.EventId;
    }
}
