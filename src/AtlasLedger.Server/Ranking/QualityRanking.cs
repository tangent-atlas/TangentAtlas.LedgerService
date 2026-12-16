// <copyright file="QualityRanking.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// The quality ranking (TA500Q, <see cref="QualityRules"/>) from a market-value ranking and each company's profitability:
    /// pure, no network, no storage.  The forward test's <c>quality.rank</c>, row for row.
    /// </summary>
    public static class QualityRanking
    {
        /// <summary>
        /// The most profitable of the largest companies: each company's percentile within its group (gross profitability,
        /// or return on assets), most profitable first; ties by the measure, then by market value, then by CIK.
        /// </summary>
        /// <param name="largestFirst">The market-value ranking's companies, largest first.</param>
        /// <param name="profitability">Each company's profitability by CIK (null or missing: not ranked).</param>
        /// <param name="day">The day ranked at (the market-value ranking's trading day).</param>
        /// <param name="universe">How many of the largest are examined.</param>
        /// <param name="size">How many are returned at most (all ranked when null).</param>
        /// <returns>The ranked companies, the most profitable first.</returns>
        public static IReadOnlyList<QualityRankedCompany> Rank(
            IEnumerable<RankedCompany> largestFirst,
            IReadOnlyDictionary<string, Profitability?> profitability,
            DateOnly day,
            int universe = QualityRules.Universe,
            int? size = null)
        {
            ArgumentNullException.ThrowIfNull(largestFirst);
            ArgumentNullException.ThrowIfNull(profitability);
            var rows = new List<(RankedCompany Company, string Kind, ProfitYear Year)>();
            foreach (var company in largestFirst.Take(universe))
            {
                if (company.Cik.Length > 0 && profitability.GetValueOrDefault(company.Cik) is { } facts && facts.Latest(day) is { } year)
                {
                    rows.Add((company, facts.Kind, year));
                }
            }

            var scored = new List<(double Percentile, RankedCompany Company, string Kind, ProfitYear Year)>();
            foreach (var kind in new[] { QualityRules.GrossProfitability, QualityRules.ReturnOnAssets })
            {
                var group = rows.Where(row => row.Kind == kind).ToList();
                var percentiles = Percentiles([.. group.Select(row => row.Year.Value)]);
                scored.AddRange(group.Select((row, index) => (percentiles[index], row.Company, row.Kind, row.Year)));
            }

            return
            [
                .. scored
                    .OrderByDescending(row => row.Percentile)
                    .ThenByDescending(row => row.Year.Value)
                    .ThenByDescending(row => row.Company.Value)
                    .ThenBy(row => row.Company.Cik, StringComparer.Ordinal)
                    .Take(size ?? int.MaxValue)
                    .Select((row, index) => new QualityRankedCompany(index + 1, row.Company, row.Kind, row.Year.Value, row.Percentile, row.Year.End)),
            ];
        }

        /// <summary>
        /// Each value's percentile within the list: its average rank (1 the lowest) ÷ the count, as pandas' <c>rank(pct=True)</c>.
        /// </summary>
        /// <param name="values">The values.</param>
        /// <returns>The percentiles, in the same order.</returns>
        public static double[] Percentiles(IReadOnlyList<double> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            var order = Enumerable.Range(0, values.Count).OrderBy(index => values[index]).ToArray();
            var ranks = new double[values.Count];
            for (var i = 0; i < order.Length;)
            {
                var j = i;
                while (j + 1 < order.Length && values[order[j + 1]] == values[order[i]])
                {
                    j++;
                }

                for (var k = i; k <= j; k++)
                {
                    ranks[order[k]] = ((i + j) / 2.0) + 1;
                }

                i = j + 1;
            }

            return [.. ranks.Select(rank => rank / values.Count)];
        }
    }
}
