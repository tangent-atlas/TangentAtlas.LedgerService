// <copyright file="IBrokerOrderFeed.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System.Collections.Generic;
    using System.Threading;

    /// <summary>A broker that pushes changes to orders.  Brokers without one are polled with <see cref="IBroker.GetOrdersAsync"/>.</summary>
    public interface IBrokerOrderFeed
    {
        /// <summary>Watches an account's orders: each change is the order as it now stands.</summary>
        /// <param name="connection">The customer's connection.</param>
        /// <param name="account">The account.</param>
        /// <param name="cancellationToken">Stops watching.</param>
        /// <returns>The orders, as they change.</returns>
        IAsyncEnumerable<BrokerOrder> WatchOrdersAsync(BrokerConnection connection, BrokerAccountId account, CancellationToken cancellationToken);
    }
}
