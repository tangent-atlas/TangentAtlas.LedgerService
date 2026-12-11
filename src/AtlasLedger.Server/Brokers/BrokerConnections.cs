// <copyright file="BrokerConnections.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using TangentAtlas.Brokers;

    /// <summary>
    /// The brokers the ledger reaches, one route for each <see cref="EventSource"/>, and each household's sign-in at each.  A
    /// household has one sign-in per broker, shared by everything that talks to the broker: a new sign-in can end the one before.
    /// </summary>
    public sealed class BrokerConnections
    {
        private readonly Dictionary<EventSource, IBrokerRoute> routes;
        private readonly Dictionary<(EventSource Source, Guid TenantId), Task<BrokerConnection>> signIns = [];
        private readonly Lock gate = new();

        /// <summary>Initializes a new instance of the <see cref="BrokerConnections"/> class.</summary>
        /// <param name="routes">The routes.  The last registered for a broker wins, as services do: a test puts its own in place of the server's.</param>
        public BrokerConnections(IEnumerable<IBrokerRoute> routes)
        {
            ArgumentNullException.ThrowIfNull(routes);
            this.routes = routes.GroupBy(route => route.Source).ToDictionary(group => group.Key, group => group.Last());
        }

        /// <summary>Gets how many brokers there are.</summary>
        public int Count => this.routes.Count;

        /// <summary>Finds the route to a broker.</summary>
        /// <param name="source">The broker.</param>
        /// <returns>The route; null when the ledger has none.</returns>
        public IBrokerRoute? Find(EventSource source) => this.routes.GetValueOrDefault(source);

        /// <summary>Connects to a broker and signs the household in, unless it is signed in already.</summary>
        /// <param name="route">The broker.</param>
        /// <param name="tenantId">The household.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The broker and the household's sign-in there.</returns>
        public async Task<(IBroker Broker, BrokerConnection Connection)> ConnectAsync(IBrokerRoute route, Guid tenantId, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(route);
            var broker = await route.GetBrokerAsync(cancellationToken).ConfigureAwait(false);
            var key = (route.Source, tenantId);
            Task<BrokerConnection> signIn;
            lock (this.gate)
            {
                if (!this.signIns.TryGetValue(key, out signIn!) || signIn.IsFaulted || signIn.IsCanceled)
                {
                    signIn = route.SignInAsync(tenantId, CancellationToken.None);
                    this.signIns[key] = signIn;
                }
            }

            return (broker, await signIn.WaitAsync(cancellationToken).ConfigureAwait(false));
        }

        /// <summary>
        /// Forgets a sign-in the broker no longer takes, so the next call signs in again.  A newer sign-in is kept: two callers
        /// turned away at once sign in once.
        /// </summary>
        /// <param name="source">The broker.</param>
        /// <param name="tenantId">The household.</param>
        /// <param name="connection">The sign-in the broker turned away.</param>
        public void Forget(EventSource source, Guid tenantId, BrokerConnection connection)
        {
            lock (this.gate)
            {
                if (this.signIns.TryGetValue((source, tenantId), out var signIn) && (!signIn.IsCompletedSuccessfully || signIn.Result == connection))
                {
                    this.signIns.Remove((source, tenantId));
                }
            }
        }
    }
}
