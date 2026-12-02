// <copyright file="OrderCancelledEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>The broker cancelled a broker order: what it filled stands.</summary>
    public sealed record OrderCancelledEvent : BrokerAnswerEvent;
}
