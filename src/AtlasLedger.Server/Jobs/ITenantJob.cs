// <copyright file="ITenantJob.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A task: a job that runs to completion for one tenant.  Write the class, give it a <see cref="JobAttribute"/>, and it
    /// can be scheduled or run by hand: nothing else to register.
    /// </summary>
    public interface ITenantJob
    {
        /// <summary>
        /// Runs the task for a tenant.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="cancellationToken">Cancelled when its schedule is turned off, changed or deleted, or the server
        /// stops: stop at the next safe point.</param>
        /// <returns>What happened, in a few words, for the job's status.</returns>
        Task<string> RunAsync(Guid tenantId, CancellationToken cancellationToken);
    }
}
