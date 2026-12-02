// <copyright file="EdgarComparison.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;

    /// <summary>
    /// The shares a ranking used for one company on one day, beside what the company told the SEC.
    /// </summary>
    /// <param name="Code">The listing the company was held through.</param>
    /// <param name="Day">The ranking's trading day.</param>
    /// <param name="Ours">The shares the ranking used, in the listing's units.</param>
    /// <param name="Edgar">The SEC cover count nearest to it (all classes, or one class), carried forward over any split since, in the listing's units; null when EDGAR has none within <see cref="EdgarCheck.Recent"/> days.</param>
    /// <param name="AsOf">The day the SEC count is as of.</param>
    /// <param name="Form">The filing it comes from.</param>
    public sealed record EdgarComparison(string Code, DateOnly Day, decimal Ours, decimal? Edgar, DateOnly? AsOf, string Form)
    {
        /// <summary>Gets ours against EDGAR's, as a fraction: +0.10 is 10% more shares than EDGAR's.</summary>
        public decimal? Gap => this.Edgar is { } edgar && edgar > 0m ? (this.Ours / edgar) - 1m : null;

        /// <summary>Gets a value indicating whether the two agree within <see cref="EdgarCheck.Tolerance"/>.</summary>
        public bool Agrees => this.Gap is { } gap && Math.Abs(gap) <= EdgarCheck.Tolerance;
    }
}
