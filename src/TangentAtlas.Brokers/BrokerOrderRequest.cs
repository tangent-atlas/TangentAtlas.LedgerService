// <copyright file="BrokerOrderRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>An order to preview and place.</summary>
    /// <param name="ClientOrderId">Our ID for the order: the same on every attempt, so a broker that keeps it never takes the order twice.</param>
    /// <param name="SecurityId">The broker's security ID.</param>
    /// <param name="Side">Which way it trades.</param>
    /// <param name="Quantity">Whole shares.</param>
    /// <param name="Type">How it is priced.</param>
    /// <param name="Duration">How long it stands.</param>
    /// <param name="LimitPrice">The limit, for limit orders.</param>
    /// <param name="StopPrice">The stop, for stop orders.</param>
    public sealed record BrokerOrderRequest(
        string ClientOrderId,
        string SecurityId,
        BrokerSide Side,
        decimal Quantity,
        BrokerOrderType Type,
        BrokerDuration Duration = BrokerDuration.Day,
        decimal? LimitPrice = null,
        decimal? StopPrice = null);
}
