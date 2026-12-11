// <copyright file="IBrokerRoute.cs" company="Tangent Atlas">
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
    /// How the ledger reaches one broker: the broker (connected on first use, so the ledger starts whether or not the broker is
    /// up) and how a household signs in there.
    /// </summary>
    public interface IBrokerRoute
    {
        /// <summary>Gets the source the broker's records are written under; an institution with this source trades here.</summary>
        EventSource Source { get; }

        /// <summary>Gets the broker, connecting on first use.</summary>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The broker.</returns>
        Task<IBroker> GetBrokerAsync(CancellationToken cancellationToken);

        /// <summary>Signs a household in at the broker.</summary>
        /// <param name="tenantId">The household.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The household's connection.</returns>
        Task<BrokerConnection> SignInAsync(Guid tenantId, CancellationToken cancellationToken);
    }
}
