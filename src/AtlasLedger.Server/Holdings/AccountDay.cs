// <copyright file="AccountDay.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;

    /// <summary>
    /// An account at one market day's close.
    /// </summary>
    /// <param name="Date">The market day.</param>
    /// <param name="Value">What the account was worth at the close, in its currency; null if something it held had no price
    /// (or was in another currency).</param>
    /// <param name="Flow">The value that came in (positive) or went out (negative) from outside during the day: deposits,
    /// withdrawals, journals and transfers of securities (at the day's close).</param>
    /// <param name="Return">The day's return: (value − flow) ÷ the previous day's value − 1, the flows taken as arriving at
    /// the close; null on the first day, or when a value is missing.</param>
    /// <param name="RiskFreeReturn">The day's risk-free return: the 13-week Treasury bill's yield (coupon equivalent)
    /// published for the market day before, ÷ 252; null if none is loaded.</param>
    public sealed record AccountDay(DateOnly Date, decimal? Value, decimal Flow, decimal? Return, decimal? RiskFreeReturn);
}
