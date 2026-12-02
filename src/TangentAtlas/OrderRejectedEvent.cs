// <copyright file="OrderRejectedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>The broker (or our router) refused a broker order.</summary>
    public sealed record OrderRejectedEvent : BrokerAnswerEvent;
}
