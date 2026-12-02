// <copyright file="AccountDay.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;

    /// <summary>
    /// An account at one market day's close.
    /// </summary>
    /// <param name="Date">The market day.</param>
    /// <param name="Value">What the account was worth at the close; null if something it held had no price.</param>
    /// <param name="Flow">What came in (positive) or went out (negative) from outside during the day.</param>
    /// <param name="Return">The day's return: (value − flow) ÷ the previous value − 1.</param>
    /// <param name="RiskFreeReturn">The day's risk-free return (the 13-week Treasury bill rate ÷ 252).</param>
    public sealed record AccountDay(DateOnly Date, decimal? Value, decimal Flow, decimal? Return, decimal? RiskFreeReturn);
}
