// <copyright file="JobKind.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Jobs
{
    /// <summary>
    /// The two kinds of job.
    /// </summary>
    public enum JobKind
    {
        /// <summary>A task: runs to completion, at its schedule's times or when run by hand (<see cref="ITenantJob"/>).</summary>
        Task,

        /// <summary>A service: runs until stopped, while on by hand or inside its schedule's window (<see cref="ITenantService"/>).</summary>
        Service,
    }
}
