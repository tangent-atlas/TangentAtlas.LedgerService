// <copyright file="ScheduleFire.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Quartz;

    /// <summary>
    /// The one Quartz job: a schedule's time has come.  It hands the work to the <see cref="JobRunner"/> and returns at
    /// once, so a long run never holds one of Quartz's threads.
    /// </summary>
    public sealed class ScheduleFire : IJob
    {
        /// <summary>The job data key of the tenant.</summary>
        public const string TenantIdKey = "TenantId";

        /// <summary>The job data key of the schedule.</summary>
        public const string JobScheduleIdKey = "JobScheduleId";

        /// <summary>The job data key of the job's key.</summary>
        public const string JobKey = "Job";

        /// <summary>The job data key of what to do.</summary>
        public const string ActionKey = "Action";

        /// <summary>Run a task.</summary>
        public const string Run = "Run";

        /// <summary>Start a service.</summary>
        public const string Start = "Start";

        /// <summary>Stop a service.</summary>
        public const string Stop = "Stop";

        private readonly JobRegistry registry;

        private readonly JobRunner runner;

        /// <summary>
        /// Initializes a new instance of the <see cref="ScheduleFire"/> class.
        /// </summary>
        /// <param name="registry">The jobs.</param>
        /// <param name="runner">Runs them.</param>
        public ScheduleFire(JobRegistry registry, JobRunner runner)
        {
            this.registry = registry;
            this.runner = runner;
        }

        /// <inheritdoc/>
        public ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            var data = context.MergedJobDataMap;
            var tenantId = Guid.Parse(data.GetString(TenantIdKey)!);
            var scheduleId = Guid.Parse(data.GetString(JobScheduleIdKey)!);
            var key = data.GetString(JobKey)!;
            if (this.registry.Find(key) is { } job)
            {
                switch (data.GetString(ActionKey))
                {
                    case Run:
                        this.runner.StartTask(tenantId, job, scheduleId);
                        break;
                    case Start:
                        this.runner.StartService(tenantId, job, scheduleId, JobRunReason.Window);
                        break;
                    case Stop:
                        this.runner.Stop(tenantId, key, scheduleId);
                        break;
                }
            }

            return ValueTask.CompletedTask;
        }
    }
}
