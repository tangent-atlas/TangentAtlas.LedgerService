// <copyright file="OrderAcceptedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>The broker accepted a broker order.</summary>
    public sealed record OrderAcceptedEvent : BrokerAnswerEvent;
}
