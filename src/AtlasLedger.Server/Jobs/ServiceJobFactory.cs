// <copyright file="ServiceJobFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.DependencyInjection;
    using Quartz;
    using Quartz.Extensibility;

    /// <summary>
    /// Makes Quartz's jobs from the server's services.
    /// </summary>
    internal sealed class ServiceJobFactory(IServiceProvider services) : IJobFactory
    {
        /// <inheritdoc/>
        public ValueTask<JobScope> CreateJob(TriggerFiredBundle bundle, IScheduler scheduler, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(bundle);
            return ValueTask.FromResult(new JobScope((IJob)ActivatorUtilities.CreateInstance(services, bundle.JobDetail.JobType.Type), null));
        }

        /// <inheritdoc/>
        public ValueTask ReturnJob(JobScope scope, CancellationToken cancellationToken)
        {
            (scope.Job as IDisposable)?.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
