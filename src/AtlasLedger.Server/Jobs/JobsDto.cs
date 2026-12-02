// <copyright file="JobsDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>
    /// A tenant's jobs.
    /// </summary>
    /// <param name="Jobs">Every job the server has, and what it is doing for the tenant.</param>
    /// <param name="Schedules">The tenant's schedule rows as the scheduler holds them.</param>
    /// <param name="Runs">The tenant's latest runs, newest first.</param>
    public sealed record JobsDto(IReadOnlyList<JobDto> Jobs, IReadOnlyList<ScheduleState> Schedules, IReadOnlyList<JobRunDto> Runs);
}
