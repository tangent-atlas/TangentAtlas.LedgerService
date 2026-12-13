// <copyright file="PoolValue.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// Everything a pool holds in one currency, at the latest prices, whatever their time (founder, December 12: one latest
    /// price, the broker's, seeded with last night's close). Allocations don't change it: each pair's legs sum to zero.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Value">The value.</param>
    /// <param name="IsCurrent">Whether every holding it trades is priced by a quote from the current market day: only then
    /// does anything in the currency trade.</param>
    public sealed record PoolValue(Guid PortfolioId, string Currency, decimal Value, bool IsCurrent = true);
}
