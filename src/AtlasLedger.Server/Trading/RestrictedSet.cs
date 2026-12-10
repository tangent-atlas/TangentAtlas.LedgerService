// <copyright file="RestrictedSet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The companies a portfolio's model may not hold: its own restrictions, its parents', and those of portfolios between it and the accounts it governs.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Keys">The restrictions' keys (scheme and code).</param>
    public sealed record RestrictedSet(Guid PortfolioId, IReadOnlySet<string> Keys);
}
