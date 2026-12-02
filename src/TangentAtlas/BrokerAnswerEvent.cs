// <copyright file="BrokerAnswerEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>The broker's answer about a broker order.</summary>
    public abstract record BrokerAnswerEvent : OrderEvent
    {
        /// <summary>Gets the broker order.</summary>
        public required Guid BrokerOrderId { get; init; }

        /// <summary>Gets when the broker said it.</summary>
        public required DateTimeOffset ReportTime { get; init; }

        /// <summary>Gets what the broker said, in words.</summary>
        public string? Text { get; init; }
    }
}
