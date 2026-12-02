// <copyright file="ScheduleState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// A schedule row as the scheduler holds it: what it asks for, whether it can be acted on, and when it next starts and
    /// stops.  In memory only.
    /// </summary>
    /// <param name="JobScheduleId">The schedule.</param>
    /// <param name="Job">The job's key.</param>
    /// <param name="Kind">Task or service, if the job is known.</param>
    /// <param name="Status">What the row asks for.</param>
    /// <param name="CronSchedule">When a task runs, or a service starts.</param>
    /// <param name="StopSchedule">When a service stops.</param>
    /// <param name="TimeZone">The zone the cron expressions are read in.</param>
    /// <param name="Description">The row's description.</param>
    /// <param name="Problem">Why the row can't be acted on, or null.</param>
    /// <param name="NextStart">When a task next runs, or a service next starts.</param>
    /// <param name="NextStop">When a service next stops.</param>
    public sealed record ScheduleState(
        Guid JobScheduleId,
        string Job,
        JobKind? Kind,
        JobStatus Status,
        string? CronSchedule,
        string? StopSchedule,
        string? TimeZone,
        string? Description,
        string? Problem,
        DateTimeOffset? NextStart,
        DateTimeOffset? NextStop);
}
