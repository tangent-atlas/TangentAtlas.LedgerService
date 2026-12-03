// <copyright file="EdgarCheck.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// A cross-check of the share counts a ranking used against what each company told the SEC: no input to any ranking,
    /// only a check of them (founder, December 2: EDGAR as a cross-check; not a second source, decision of December 1).
    /// <list type="bullet">
    /// <item>The SEC count is the company's count (the cover's, or failing that the balance sheet's or the quarter's average:
    /// <see cref="EdgarSharesSource"/>) as of the latest day on or before the ranking's trading day, and no more than
    /// <see cref="Recent"/> days before it, from a filing made by that day.  A filing states its counts in the units of
    /// its own day, a balance sheet's restated for a split made before it was filed (Alphabet's June 30, 2022 count, filed
    /// after its 20-for-1 of July 15; a past quarter's count stated again in a later filing), so a confirmed split after the filing and by the ranking day carries the count forward, and one before doesn't.</item>
    /// <item>Classes: the vendor states a company's shares either for all its classes together or for one; the two agree
    /// if ours is within <see cref="Tolerance"/> of all the classes added together (each in the listing's units:
    /// Berkshire's Class A counted as 1,500 Class B) or of any one class.</item>
    /// </list>
    /// The cover count is as of a day a few weeks after the quarter end the ranking's count comes from, and an average
    /// runs over the quarter before it, so buybacks and issues in between show as gaps of a percent or two;
    /// <see cref="Tolerance"/> lets those pass.
    /// </summary>
    public static class EdgarCheck
    {
        /// <summary>The largest gap taken as agreement: 5%.</summary>
        public const decimal Tolerance = 0.05m;

        /// <summary>The most days a cover count may be older than the ranking day.</summary>
        public const int Recent = 200;

        /// <summary>Compares the shares a ranking used with the SEC's.</summary>
        /// <param name="code">The listing the company was held through.</param>
        /// <param name="day">The ranking's trading day.</param>
        /// <param name="ours">The shares the ranking used, in the listing's units.</param>
        /// <param name="counts">The company's cover counts from EDGAR, in any order.</param>
        /// <param name="splits">The listing's splits.</param>
        /// <returns>The comparison.</returns>
        public static EdgarComparison Compare(string code, DateOnly day, decimal ours, IEnumerable<EdgarCoverCount> counts, IEnumerable<ShareSplit> splits)
        {
            ArgumentNullException.ThrowIfNull(code);
            ArgumentNullException.ThrowIfNull(counts);
            ArgumentNullException.ThrowIfNull(splits);
            var cover = counts
                .Where(count => count.AsOf <= day && count.Filed <= day && count.AsOf > day.AddDays(-Recent) && count.Classes.Count > 0)
                .OrderByDescending(count => count.AsOf)
                .ThenByDescending(count => count.Filed)
                .FirstOrDefault();
            if (cover is null)
            {
                return new EdgarComparison(code, day, ours, null, null, string.Empty);
            }

            var since = splits.Where(split => split.IsConfirmed && split.Date > cover.Filed && split.Date <= day).Aggregate(1m, (product, split) => product * split.Ratio);
            var choices = cover.Classes.Select(count => RankingRules.InClassUnits(code, count) * since).ToList();
            choices.Insert(0, choices.Sum());
            var nearest = choices.OrderBy(choice => choice > 0m && ours > 0m ? Math.Abs(Math.Log((double)(ours / choice))) : double.MaxValue).First();
            return new EdgarComparison(code, day, ours, nearest, cover.AsOf, cover.Form);
        }
    }
}
