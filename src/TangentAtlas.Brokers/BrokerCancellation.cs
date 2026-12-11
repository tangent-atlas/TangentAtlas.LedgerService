// <copyright file="BrokerCancellation.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>Where an order stands after a request to cancel it.</summary>
    /// <param name="OrderId">The broker's order ID.</param>
    /// <param name="Status">Its status now: cancelled, cancel requested, or what beat the request (filled).</param>
    /// <param name="Reason">Why it couldn't be cancelled, if it couldn't.</param>
    public sealed record BrokerCancellation(string OrderId, BrokerOrderStatus Status, string? Reason);
}
