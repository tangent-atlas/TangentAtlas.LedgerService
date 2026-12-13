// <copyright file="TradingWindowFact.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// Whether orders may go out now: the trading window (from the market-on-close sweep to the close, on a market day) and the trading switch. The clock is state like any other.
    /// </summary>
    /// <param name="TradingDay">The market day, in New York.</param>
    /// <param name="Now">The time, to the minute.</param>
    /// <param name="IsOpen">Whether the window is open and the trading switch is on.</param>
    public sealed record TradingWindowFact(DateOnly TradingDay, DateTimeOffset Now, bool IsOpen);
}
