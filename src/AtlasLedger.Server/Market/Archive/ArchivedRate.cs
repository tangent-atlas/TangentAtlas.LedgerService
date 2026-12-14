// <copyright file="ArchivedRate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>A rate for a day (eodhd.Rate).</summary>
    /// <param name="Code">The series (TBILL-13W).</param>
    /// <param name="Date">The day.</param>
    /// <param name="Rate">The rate, as a fraction a year.</param>
    public sealed record ArchivedRate(string Code, DateOnly Date, decimal Rate);
}
