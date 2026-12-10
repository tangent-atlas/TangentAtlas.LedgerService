// <copyright file="PoolValue.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// Everything a pool holds in one currency, at the latest prices. Allocations don't change it: each pair's legs sum to zero.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Value">The value.</param>
    public sealed record PoolValue(Guid PortfolioId, string Currency, decimal Value);
}
