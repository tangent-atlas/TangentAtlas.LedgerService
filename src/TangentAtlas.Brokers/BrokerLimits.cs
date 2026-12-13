// <copyright file="BrokerLimits.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;
    using System.Collections.Generic;

    /// <summary>What a broker takes and allows.  The ledger asks this instead of asking which broker it is.</summary>
    public sealed record BrokerLimits
    {
        /// <summary>Gets the order types it takes.</summary>
        public required IReadOnlySet<BrokerOrderType> OrderTypes { get; init; }

        /// <summary>Gets the durations it takes.</summary>
        public required IReadOnlySet<BrokerDuration> Durations { get; init; }

        /// <summary>Gets the most orders one placement (or preview) may carry.</summary>
        public int MaximumOrdersPerRequest { get; init; } = 1;

        /// <summary>Gets the most securities one request for quotes may name.</summary>
        public int MaximumQuotesPerRequest { get; init; } = 100;

        /// <summary>Gets the longest date range a list may ask for.</summary>
        public int MaximumDateRangeDays { get; init; } = 365;

        /// <summary>Gets the requests allowed per minute, if known.</summary>
        public int? RequestsPerMinute { get; init; }

        /// <summary>Gets who the rate limit is counted for.</summary>
        public BrokerRateLimitScope RateLimitScope { get; init; }

        /// <summary>Gets the time zone of the broker's market day (an IANA name).</summary>
        public string MarketTimeZone { get; init; } = "America/New_York";

        /// <summary>Gets the last time of day a market-on-close order is taken.</summary>
        public TimeOnly MarketOnCloseCutoff { get; init; } = new(15, 50);

        /// <summary>Gets the time the market closes.</summary>
        public TimeOnly MarketClose { get; init; } = new(16, 0);

        /// <summary>Gets a value indicating whether the broker keeps our order ID on its orders.</summary>
        public bool KeepsClientOrderId { get; init; }

        /// <summary>Gets a value indicating whether the broker previews at its end (else the adapter checks on our side).</summary>
        public bool PreviewsAtBroker { get; init; }

        /// <summary>Gets how many days a transaction may still change after it is first reported.</summary>
        public int TransactionRevisionDays { get; init; } = 3;

        /// <summary>Gets the currency its accounts' cash is in.</summary>
        public required string SettlementCurrency { get; init; }
    }
}
