// <copyright file="TargetSet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A pool's targets in one currency: every line's fraction (scaled by the thermostat), a zero for each security held that the model doesn't name, and the reserve asset's remainder.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Targets">The targets.</param>
    public sealed record TargetSet(Guid PortfolioId, string Currency, IReadOnlyList<TargetWeight> Targets);
}
