// <copyright file="DailyRate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// A rate published for a day.
    /// </summary>
    /// <param name="Date">The day.</param>
    /// <param name="Rate">The rate, as a fraction a year.</param>
    public sealed record DailyRate(DateOnly Date, decimal Rate);
}
