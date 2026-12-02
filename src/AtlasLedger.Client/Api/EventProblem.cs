// <copyright file="EventProblem.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;

    /// <summary>
    /// An event the log holds that is left out of what is derived: it can't be read, names what doesn't exist, or doesn't
    /// balance.  A correction fixes it.
    /// </summary>
    /// <param name="EventId">The event.</param>
    /// <param name="Problem">What is wrong.</param>
    public sealed record EventProblem(Guid EventId, string Problem);
}
