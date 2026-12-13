// <copyright file="EventCodec.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Reads and writes event payloads: each kind's type and current version, and the JSON they are stored as.  Old versions
    /// will be read here too, each upgraded to the current one, so the rules only ever see the current version.
    /// </summary>
    public static class EventCodec
    {
        /// <summary>
        /// The version every kind is written at.
        /// </summary>
        public const int CurrentVersion = 1;

        private static readonly JsonSerializerOptions Options = CreateOptions();

        private static readonly Dictionary<EventType, Type> Types = new Dictionary<EventType, Type>
        {
            [EventType.OpeningBalance] = typeof(OpeningBalanceEvent),
            [EventType.CashMovement] = typeof(CashMovementEvent),
            [EventType.Trade] = typeof(TradeEvent),
            [EventType.Income] = typeof(IncomeEvent),
            [EventType.Fee] = typeof(FeeEvent),
            [EventType.ReceiveAndDeliver] = typeof(ReceiveAndDeliverEvent),
            [EventType.Journal] = typeof(JournalEvent),
            [EventType.Adjustment] = typeof(AdjustmentEvent),
            [EventType.PositionOverride] = typeof(PositionOverrideEvent),
            [EventType.Correction] = typeof(CorrectionEvent),
            [EventType.OrderPlaced] = typeof(OrderPlacedEvent),
            [EventType.OrderReplaced] = typeof(OrderReplacedEvent),
            [EventType.CancelRequested] = typeof(CancelRequestedEvent),
            [EventType.BrokerOrderSent] = typeof(BrokerOrderSentEvent),
            [EventType.OrderAccepted] = typeof(OrderAcceptedEvent),
            [EventType.ExecutionReported] = typeof(ExecutionReportedEvent),
            [EventType.OrderCancelled] = typeof(OrderCancelledEvent),
            [EventType.OrderRejected] = typeof(OrderRejectedEvent),
            [EventType.OrderExpired] = typeof(OrderExpiredEvent),
            [EventType.NodeMoved] = typeof(NodeMovedEvent),
            [EventType.AllocationCleared] = typeof(AllocationClearedEvent),
        };

        private static readonly Dictionary<Type, EventType> Codes = Types.ToDictionary(item => item.Value, item => item.Key);

        /// <summary>
        /// The kind of an event.
        /// </summary>
        /// <param name="value">The event.</param>
        /// <returns>Its kind.</returns>
        public static EventType TypeOf(LedgerEvent value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return Codes.TryGetValue(value.GetType(), out var code)
                ? code
                : throw new ArgumentException($"{value.GetType().Name} is not an event kind.", nameof(value));
        }

        /// <summary>
        /// The payload of an event, as stored.
        /// </summary>
        /// <param name="value">The event.</param>
        /// <returns>Its JSON.</returns>
        public static string Encode(LedgerEvent value)
        {
            ArgumentNullException.ThrowIfNull(value);
            return JsonSerializer.Serialize(value, value.GetType(), Options);
        }

        /// <summary>
        /// Reads an event from its envelope and payload.
        /// </summary>
        /// <param name="envelope">The base columns.</param>
        /// <param name="payload">The JSON.</param>
        /// <returns>The event, with its envelope.</returns>
        /// <exception cref="FormatException">The kind or version is unknown, or the payload doesn't read as it.</exception>
        public static LedgerEvent Decode(EventEnvelope envelope, string payload)
        {
            ArgumentNullException.ThrowIfNull(envelope);
            if (!Types.TryGetValue(envelope.Type, out var type))
            {
                throw new FormatException($"{(int)envelope.Type} is not an event kind.");
            }

            if (envelope.Version != CurrentVersion)
            {
                throw new FormatException($"Version {envelope.Version} of {envelope.Type} is not known (the current version is {CurrentVersion}).");
            }

            try
            {
                var value = (LedgerEvent?)JsonSerializer.Deserialize(payload, type, Options) ?? throw new FormatException("The payload is empty.");
                return value with { Envelope = envelope };
            }
            catch (JsonException exception)
            {
                throw new FormatException($"The payload doesn't read as {envelope.Type}: {exception.Message}", exception);
            }
        }

        private static JsonSerializerOptions CreateOptions()
        {
            // Nulls are written, not left out: a field missing from a payload is then always an error, never a null.
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
            {
                RespectNullableAnnotations = true,
                RespectRequiredConstructorParameters = true,
            };
            options.Converters.Add(new JsonStringEnumConverter());
            return options;
        }
    }
}
