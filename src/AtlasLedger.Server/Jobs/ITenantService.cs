// <copyright file="ITenantService.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A service: a job that runs for one tenant until it is stopped, such as a stream of a customer's prices.  If it ends
    /// or fails while it should still be on, it is started again after a pause.
    /// </summary>
    public interface ITenantService
    {
        /// <summary>
        /// Runs the service for a tenant until it is cancelled.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="cancellationToken">Cancelled when it is to stop: turned off, its window over, or the server
        /// stopping.</param>
        /// <returns>A task that completes when the service stops.</returns>
        Task RunAsync(Guid tenantId, CancellationToken cancellationToken);
    }
}
