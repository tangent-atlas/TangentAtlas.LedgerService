// <copyright file="JobRunReason.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// Why a job ran.  Stored as a number: never renumber.
    /// </summary>
    public enum JobRunReason
    {
        /// <summary>Asked for by hand: a Requested row inserted by a person or a tool.</summary>
        Hand = 0,

        /// <summary>A schedule's time came (a task), or its row turned a service on.</summary>
        Schedule = 1,

        /// <summary>A service's window opened, or its row was set inside its window.</summary>
        Window = 2,

        /// <summary>A service that failed or ended while it should be on, started again.</summary>
        Restart = 3,
    }
}
