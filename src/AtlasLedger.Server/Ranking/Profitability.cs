// <copyright file="Profitability.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text.Json;

    /// <summary>
    /// A company's profitability by fiscal year, read from its SEC company facts (<see cref="QualityRules"/>; the forward
    /// test's <c>quality.facts_of</c>).
    /// </summary>
    /// <param name="Kind"><see cref="QualityRules.GrossProfitability"/> or <see cref="QualityRules.ReturnOnAssets"/>.</param>
    /// <param name="Years">Its fiscal years, oldest first.</param>
    public sealed record Profitability(string Kind, IReadOnlyList<ProfitYear> Years)
    {
        /// <summary>
        /// Reads a company's profitability from the SEC's company facts (<c>api/xbrl/companyfacts/CIK##########.json</c>):
        /// gross profit (the <c>GrossProfit</c> fact, or revenue less cost of revenue) ÷ total assets; or, for a company that
        /// has never reported either, net income ÷ total assets.  Each fiscal year as first reported, from 10-K filings.
        /// </summary>
        /// <param name="companyFacts">The company facts; an undefined or null element for a company the SEC has none for.</param>
        /// <returns>Its profitability, or null when it can't be measured.</returns>
        public static Profitability? Read(JsonElement companyFacts)
        {
            var gaap = Property(Property(companyFacts, "facts"), "us-gaap");
            var assets = FirstFiled([Annual(gaap, "Assets")]);
            if (assets.Count == 0)
            {
                return null;
            }

            var kind = QualityRules.GrossProfitability;
            var numerator = FirstFiled([Annual(gaap, "GrossProfit")]);
            if (numerator.Count == 0)
            {
                var revenue = FirstFiled([.. QualityRules.Revenue.Select(tag => Annual(gaap, tag))]);
                var cost = FirstFiled([.. QualityRules.Cost.Select(tag => Annual(gaap, tag))]);
                if (revenue.Count > 0 && cost.Count > 0)
                {
                    numerator = revenue.Where(pair => cost.ContainsKey(pair.Key))
                        .ToDictionary(pair => pair.Key, pair => (Filed: Later(pair.Value.Filed, cost[pair.Key].Filed), Value: pair.Value.Value - cost[pair.Key].Value));
                }
            }

            if (numerator.Count == 0)
            {
                kind = QualityRules.ReturnOnAssets;
                numerator = FirstFiled([.. QualityRules.NetIncome.Select(tag => Annual(gaap, tag))]);
            }

            var years = numerator
                .Where(pair => assets.TryGetValue(pair.Key, out var total) && total.Value > 0)
                .Select(pair => new ProfitYear(pair.Key, Later(pair.Value.Filed, assets[pair.Key].Filed), pair.Value.Value / assets[pair.Key].Value))
                .OrderBy(year => year.End)
                .ToList();
            return years.Count > 0 ? new Profitability(kind, years) : null;
        }

        /// <summary>
        /// A tag's full-fiscal-year values in US dollars from 10-K filings (the forward test's <c>quality.annual</c>): an
        /// instant (total assets) or a period of <see cref="QualityRules.YearDaysLeast"/> to <see cref="QualityRules.YearDaysMost"/> days.
        /// </summary>
        /// <param name="gaap">The company facts' <c>us-gaap</c> object.</param>
        /// <param name="tag">The tag.</param>
        /// <returns>(period end, filed, value), in the order the SEC lists them.</returns>
        public static IReadOnlyList<(DateOnly End, DateOnly Filed, double Value)> Annual(JsonElement gaap, string tag)
        {
            var rows = new List<(DateOnly End, DateOnly Filed, double Value)>();
            var units = Property(Property(Property(gaap, tag), "units"), "USD");
            if (units.ValueKind != JsonValueKind.Array)
            {
                return rows;
            }

            foreach (var unit in units.EnumerateArray())
            {
                if (!Text(Property(unit, "form")).StartsWith("10-K", StringComparison.Ordinal))
                {
                    continue;
                }

                var end = Date(Property(unit, "end"));
                if (Text(Property(unit, "start")) is { Length: > 0 } start)
                {
                    var days = end.DayNumber - Date(start).DayNumber;
                    if (days is < QualityRules.YearDaysLeast or > QualityRules.YearDaysMost)
                    {
                        continue;
                    }
                }

                rows.Add((end, Date(Property(unit, "filed")), Number(Property(unit, "val"))));
            }

            return rows;
        }

        /// <summary>
        /// Each fiscal year end as first reported, across the tags in order (the forward test's <c>quality.first_filed</c>):
        /// the earliest filing wins, and the first tag wins a tie.
        /// </summary>
        /// <param name="series">Each tag's values.</param>
        /// <returns>By fiscal year end: when it was filed and its value.</returns>
        public static Dictionary<DateOnly, (DateOnly Filed, double Value)> FirstFiled(IReadOnlyList<IReadOnlyList<(DateOnly End, DateOnly Filed, double Value)>> series)
        {
            ArgumentNullException.ThrowIfNull(series);
            var first = new Dictionary<DateOnly, (DateOnly Filed, double Value)>();
            foreach (var (end, filed, value) in series.SelectMany(rows => rows).OrderBy(row => row.Filed))
            {
                first.TryAdd(end, (filed, value));
            }

            return first;
        }

        /// <summary>
        /// The latest fiscal year known by a day, if it ended within <see cref="QualityRules.FreshDays"/> of it (the forward
        /// test's <c>quality.latest</c>).
        /// </summary>
        /// <param name="day">The ranking day.</param>
        /// <returns>The year, or null.</returns>
        public ProfitYear? Latest(DateOnly day)
        {
            var year = this.Years.Where(year => year.Known <= day).MaxBy(year => year.End);
            return year is not null && year.End >= day.AddDays(-QualityRules.FreshDays) ? year : null;
        }

        private static DateOnly Later(DateOnly first, DateOnly second) => first > second ? first : second;

        private static JsonElement Property(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

        private static string Text(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => element.GetRawText(),
            _ => string.Empty,
        };

        private static DateOnly Date(JsonElement element) => Date(Text(element));

        private static DateOnly Date(string text) => DateOnly.ParseExact(text[..Math.Min(10, text.Length)], "yyyy-MM-dd", CultureInfo.InvariantCulture);

        private static double Number(JsonElement element) => element.ValueKind == JsonValueKind.Number
            ? element.GetDouble()
            : double.Parse(Text(element), NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
