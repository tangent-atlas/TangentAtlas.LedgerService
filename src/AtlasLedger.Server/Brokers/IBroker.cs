// <copyright file="IBroker.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;

    /// <summary>
    /// A broker, as the router sees it: a place to send orders and cancels, and to ask what happened.  Every answer is the
    /// broker's whole account of an order so far (the router records only what it hasn't), so a lost answer costs nothing:
    /// the next question gets it again.  Wiring a real broker is implementing this.
    /// </summary>
    public interface IBroker
    {
        /// <summary>
        /// Gets which broker this is: the <see cref="EventSource"/> broker orders name and reports are recorded under.
        /// </summary>
        EventSource Source { get; }

        /// <summary>
        /// Sends an order.
        /// </summary>
        /// <param name="order">The order.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>Everything the broker has reported about the order.</returns>
        Task<IReadOnlyList<BrokerReport>> PlaceAsync(BrokerOrderRequest order, CancellationToken cancellationToken);

        /// <summary>
        /// Asks to cancel an order.  The answer says whether it was (a cancelled report) or fills beat it.
        /// </summary>
        /// <param name="order">The order.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>Everything the broker has reported about the order.</returns>
        Task<IReadOnlyList<BrokerReport>> CancelAsync(BrokerOrderRequest order, CancellationToken cancellationToken);

        /// <summary>
        /// Asks what has happened to an order.
        /// </summary>
        /// <param name="order">The order.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>Everything the broker has reported about the order; empty if the broker has never heard of it.</returns>
        Task<IReadOnlyList<BrokerReport>> GetReportsAsync(BrokerOrderRequest order, CancellationToken cancellationToken);
    }
}
