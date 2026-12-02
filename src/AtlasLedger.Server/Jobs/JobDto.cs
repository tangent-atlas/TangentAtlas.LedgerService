// <copyright file="JobDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    using AtlasLedger.Model;

    /// <summary>
    /// A job the server has, and what it is doing for the tenant, from the tenant's JobRun log.
    /// </summary>
    /// <param name="Job">Its key.</param>
    /// <param name="Kind">Task or service.</param>
    /// <param name="MarketDaysOnly">Whether its schedules skip market holidays.</param>
    /// <param name="Running">The run in progress, if any.</param>
    /// <param name="Last">The latest run that has ended, if any.</param>
    public sealed record JobDto(string Job, JobKind Kind, bool MarketDaysOnly, JobRunDto? Running, JobRunDto? Last);
}
