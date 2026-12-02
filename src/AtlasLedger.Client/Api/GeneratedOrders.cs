// <copyright file="GeneratedOrders.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    /// <summary>
    /// What one run of the order generator wrote.
    /// </summary>
    /// <param name="Orders">Orders written.</param>
    /// <param name="BrokerOrders">Broker orders written, one per account in each order.</param>
    /// <param name="Waiting">Accounts left out because a price was missing or stale.</param>
    /// <param name="Reason">Why nothing was written, when nothing could be.</param>
    public sealed record GeneratedOrders(int Orders, int BrokerOrders, int Waiting, string? Reason);
}
