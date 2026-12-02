// <copyright file="ShareSplit.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Linq;

    /// <summary>
    /// A stock split as the vendor records it: from its day on, each share is <see cref="Ratio"/> shares (8 for an 8-for-1
    /// split, 0.125 for a 1-for-8 reverse split).
    /// </summary>
    /// <param name="Date">The first day the listing traded split.</param>
    /// <param name="Ratio">New shares for each old one.</param>
    /// <param name="PriceRatio">The raw close the day before ÷ the raw close that day: about <see cref="Ratio"/> for a
    /// real split, about 1 for a record with no split behind it; null when the vendor has no closes around it.</param>
    /// <param name="Source">For a split from the corrections list, the filing that shows it; null for the vendor's.</param>
    public sealed record ShareSplit(DateOnly Date, decimal Ratio, decimal? PriceRatio = null, string? Source = null)
    {
        /// <summary>
        /// Gets a value indicating whether the ratio is a split's: a simple one, p for q with q no more than 10 (2, 3, 10,
        /// 3-for-2, 1-for-8).  The vendor also records spin-offs as "splits" (AT&amp;T's 1.324 of April 11, 2022, for Warner
        /// Bros. Discovery; IBM's 1.046 for Kyndryl), and on occasion a spin-off and a reverse split on the same day as one
        /// (Honeywell's 0.9535 of June 29, 2026: ½ × 1.907); in a spin-off the share count doesn't change.
        /// </summary>
        public bool IsSimple => Enumerable.Range(1, 10).Any(denominator =>
        {
            var numerator = this.Ratio * denominator;
            return Math.Round(numerator) >= 1m && Math.Abs(numerator - Math.Round(numerator)) < 0.0001m;   // ⅓ × 3 may be 0.99999…
        });

        /// <summary>
        /// Gets a value indicating whether it is applied as a split: a simple ratio, and the closes bear it out (the price
        /// moved nearer the ratio than no move at all).  A simple split with no closes around it is taken as recorded.
        /// </summary>
        public bool IsConfirmed => this.IsSimple && (this.PriceRatio is not { } moved || moved <= 0m
            || Math.Abs(Math.Log((double)moved) - Math.Log((double)this.Ratio)) < Math.Abs(Math.Log((double)moved)));
    }
}
