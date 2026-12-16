// <copyright file="ProfitYear.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>A company's profitability for one fiscal year.</summary>
    /// <param name="End">The fiscal year's end.</param>
    /// <param name="Known">The later filing date of the measure's facts: the first day the year can be used.</param>
    /// <param name="Value">The measure: gross profit ÷ total assets, or net income ÷ total assets.</param>
    public sealed record ProfitYear(DateOnly End, DateOnly Known, double Value);
}
