// <copyright file="PlayMoneyRoute.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using TangentAtlas.Brokers;

    /// <summary>
    /// The Play Money Brokerage.  The ledger is its operator: it opens each household as a customer there, by the tenant's ID, and
    /// each sign-in is a new token, kept only in memory.  Nothing about the Brokerage is stored in the ledger.
    /// </summary>
    /// <param name="connect">Connects to the Brokerage (over HTTP; in a test, its books in the same process).</param>
    /// <param name="source">The source its records are written under: Play Money's, or another's in a test.</param>
    public sealed class PlayMoneyRoute(Func<CancellationToken, Task<IBroker>> connect, EventSource source = EventSource.Simulator) : IBrokerRoute
    {
        private readonly Lock gate = new();
        private Task<IBroker>? connected;

        /// <inheritdoc/>
        public EventSource Source => source;

        /// <summary>Makes a route to a Play Money broker already connected (in a test, its books).</summary>
        /// <param name="broker">The broker, which must also open accounts (<see cref="IPlayMoneyAccounts"/>).</param>
        /// <param name="source">The source its records are written under.</param>
        /// <returns>The route.</returns>
        public static PlayMoneyRoute To(IBroker broker, EventSource source = EventSource.Simulator)
        {
            ArgumentNullException.ThrowIfNull(broker);
            return new PlayMoneyRoute(_ => Task.FromResult(broker), source);
        }

        /// <inheritdoc/>
        public Task<IBroker> GetBrokerAsync(CancellationToken cancellationToken)
        {
            Task<IBroker> connecting;
            lock (this.gate)
            {
                // One connection at a time; a failed one is tried again on the next call.
                if (this.connected is null || this.connected.IsFaulted || this.connected.IsCanceled)
                {
                    this.connected = connect(CancellationToken.None);
                }

                connecting = this.connected;
            }

            return connecting.WaitAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task<BrokerConnection> SignInAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            var connected = await this.GetBrokerAsync(cancellationToken).ConfigureAwait(false);
            var accounts = connected as IPlayMoneyAccounts ?? throw new InvalidOperationException("The Play Money broker doesn't open customers.");
            return await accounts.OpenCustomerAsync(tenantId.ToString("N"), cancellationToken).ConfigureAwait(false);
        }
    }
}
