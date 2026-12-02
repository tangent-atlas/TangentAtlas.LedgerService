// <copyright file="EventProblem.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;

    /// <summary>
    /// Something wrong with an event in the log: it can't be read, names what doesn't exist, or doesn't balance.  It
    /// stays in the log (nothing in it is ever changed) and is left out of what is derived; a correction fixes it.
    /// </summary>
    /// <param name="EventId">The event.</param>
    /// <param name="Problem">What is wrong.</param>
    public sealed record EventProblem(Guid EventId, string Problem);
}
