// <copyright file="PriceClockFact.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>The time a price is from, or later, unless it is stale (<see cref="TradingWindow.PricesSince"/>): the clock, as the stale prices alert reads it.</summary>
    /// <param name="Since">The time.</param>
    public sealed record PriceClockFact(DateTimeOffset Since);
}
