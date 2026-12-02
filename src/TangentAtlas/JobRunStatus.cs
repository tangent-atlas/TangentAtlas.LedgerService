// <copyright file="JobRunStatus.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Where a job's run stands.  Stored as a number: never renumber.
    /// </summary>
    public enum JobRunStatus
    {
        /// <summary>Asked for by hand, not yet taken up.</summary>
        Requested = 0,

        /// <summary>Running.</summary>
        Running = 1,

        /// <summary>A task that ran to the end (its outcome says what it did).</summary>
        Succeeded = 2,

        /// <summary>A service that was stopped.</summary>
        Stopped = 3,

        /// <summary>It failed (its outcome says why); a service is started again.</summary>
        Failed = 4,

        /// <summary>Cancelled: its schedule was turned off, changed or deleted, or the server stopped.</summary>
        Cancelled = 5,

        /// <summary>Not run: the job is unknown, a service, off, or already running.</summary>
        Refused = 6,

        /// <summary>The server stopped while it was requested or running: what it did is not confirmed.</summary>
        Interrupted = 7,
    }
}
