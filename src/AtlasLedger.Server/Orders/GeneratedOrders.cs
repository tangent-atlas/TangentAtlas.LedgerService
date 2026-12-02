// <copyright file="GeneratedOrders.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    /// <summary>
    /// What one run of the order generator did for a tenant.
    /// </summary>
    /// <param name="Orders">Orders written: one per asset and side, aggregating every account that wants it.</param>
    /// <param name="BrokerOrders">Broker orders written: one per account in each order.</param>
    /// <param name="Waiting">Accounts left out because a price was missing or stale.</param>
    /// <param name="Reason">Why nothing was written, when nothing could be.</param>
    public sealed record GeneratedOrders(int Orders, int BrokerOrders, int Waiting, string? Reason);
}
