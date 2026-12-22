// <copyright file="EntryDay.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;

    /// <summary>A day's return, as it is posted to the leaderboard.</summary>
    /// <param name="Date">The day.</param>
    /// <param name="Return">The portfolio's return, as a fraction.</param>
    /// <param name="RiskFreeReturn">The risk-free return.</param>
    public sealed record EntryDay(DateOnly Date, decimal Return, decimal RiskFreeReturn);
}
