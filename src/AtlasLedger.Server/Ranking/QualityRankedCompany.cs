// <copyright file="QualityRankedCompany.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>A company in a quality ranking.</summary>
    /// <param name="Rank">Its place, from 1 (the most profitable).</param>
    /// <param name="Company">The company as the market-value ranking has it (its listing, CIK and market value).</param>
    /// <param name="Kind">How it was measured: <see cref="QualityRules.GrossProfitability"/> or <see cref="QualityRules.ReturnOnAssets"/>.</param>
    /// <param name="Value">The measure for the fiscal year used.</param>
    /// <param name="Percentile">Its percentile within its group (1 the most profitable).</param>
    /// <param name="FiscalYearEnd">The end of the fiscal year used.</param>
    public sealed record QualityRankedCompany(int Rank, RankedCompany Company, string Kind, double Value, double Percentile, DateOnly FiscalYearEnd);
}
