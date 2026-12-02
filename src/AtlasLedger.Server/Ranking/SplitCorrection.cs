// <copyright file="SplitCorrection.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>A split the vendor doesn't record as one (merged with a spin-off on the same day, say).</summary>
    /// <param name="Code">The listing, as the vendor names it.</param>
    /// <param name="Date">The first day it traded split.</param>
    /// <param name="Ratio">New shares for each old one (0.5 for 1-for-2).</param>
    /// <param name="Source">The announcement or filing that shows it.</param>
    public sealed record SplitCorrection(string Code, DateOnly Date, decimal Ratio, string Source);
}
