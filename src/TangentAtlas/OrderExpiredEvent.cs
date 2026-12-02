// <copyright file="OrderExpiredEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>A broker order expired.</summary>
    public sealed record OrderExpiredEvent : BrokerAnswerEvent;
}
