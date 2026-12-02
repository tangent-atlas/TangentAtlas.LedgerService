// <copyright file="RankingRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.RegularExpressions;

    /// <summary>
    /// The ranking's rules (TA500), as pure functions: no network, no storage.  A port of the forward test's
    /// <c>forward/rules.py</c> (pre-registrations §20 and §23, with the November 23 amendment: head office, the ADR flag,
    /// twelve months of trading; the pool of NYSE and Nasdaq companies).  A change here changes what every personal index
    /// holds: the forward test's rules must change with it, as a new model.
    /// </summary>
    public static partial class RankingRules
    {
        /// <summary>Months a new listing trades before it is ranked (the S&amp;P 500's rule for IPOs).</summary>
        public const int SeasoningMonths = 12;

        /// <summary>One Class A share of Berkshire Hathaway in Class B shares.</summary>
        private const decimal BerkshireClassRatio = 1500m;

        /// <summary>Gets the exchanges whose companies are ranked: the broker's universe (decision of November 20).</summary>
        public static IReadOnlySet<string> Exchanges { get; } = new HashSet<string>(["NYSE", "NASDAQ"], StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The day <see cref="SeasoningMonths"/> before another: a listing with a close on or before it has traded long
        /// enough to be ranked on that day.  The 29th to 31st of a shorter month is that month's last day.
        /// </summary>
        /// <param name="day">The ranking day.</param>
        /// <returns>The seasoning day.</returns>
        public static DateOnly SeasoningDate(DateOnly day)
        {
            var month = new DateOnly(day.Year, day.Month, 1).AddMonths(-SeasoningMonths);
            return new DateOnly(month.Year, month.Month, Math.Min(day.Day, DateTime.DaysInMonth(month.Year, month.Month)));
        }

        /// <summary>
        /// Shares in the units of a listing's price: the vendor reports Berkshire Hathaway's shares in Class A equivalents in
        /// most quarters and Class B equivalents in others, against both classes.  Every other listing is taken as reported.
        /// </summary>
        /// <param name="code">The listing.</param>
        /// <param name="shares">The shares as reported.</param>
        /// <returns>The shares in the listing's units.</returns>
        public static decimal InClassUnits(string code, decimal shares) => code switch
        {
            "BRK-B" when shares < 100_000_000m => shares * BerkshireClassRatio,
            "BRK-A" when shares >= 100_000_000m => shares / BerkshireClassRatio,
            _ => shares,
        };

        /// <summary>
        /// Whether a listing is ranked: common stock of a company with its head office in the US, listed on the NYSE or
        /// Nasdaq; no partnership or depositary receipt; traded twelve months; priced, with shares reported; not excluded.
        /// </summary>
        /// <param name="candidate">The listing.</param>
        /// <param name="excludedCodes">Listings left out (none by default).</param>
        /// <param name="excludedCiks">Companies left out (none by default).</param>
        /// <returns>True if it is ranked.</returns>
        public static bool IsEligible(RankingCandidate candidate, IReadOnlySet<string>? excludedCodes = null, IReadOnlySet<string>? excludedCiks = null)
        {
            ArgumentNullException.ThrowIfNull(candidate);
            if (candidate.Close <= 0m || candidate.Shares <= 0m || !candidate.IsSeasoned)
            {
                return false;
            }

            if (!string.Equals(candidate.SecurityType, "Common Stock", StringComparison.OrdinalIgnoreCase) || !Exchanges.Contains(candidate.Exchange))
            {
                return false;
            }

            if (candidate.Country.Length > 0 && !string.Equals(candidate.Country, "US", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (Partnership().IsMatch(candidate.Name) || Depositary().IsMatch(candidate.Name))
            {
                return false;
            }

            return excludedCodes?.Contains(candidate.Code) != true && excludedCiks?.Contains(candidate.Cik) != true;
        }

        /// <summary>
        /// The largest companies by full market value.  Share classes are one company (by CIK), valued at the largest
        /// shares × price among its classes and held through its most traded class, by shares traded that day (founder, December 1: Berkshire through BRK-B, never the $700,000 BRK-A).  Ties go to the smaller key, as the
        /// forward test orders them.
        /// </summary>
        /// <param name="candidates">The listings on the ranking day.</param>
        /// <param name="size">How many companies.</param>
        /// <param name="excludedCodes">Listings left out.</param>
        /// <param name="excludedCiks">Companies left out.</param>
        /// <returns>The companies, largest first.</returns>
        public static IReadOnlyList<RankedCompany> Rank(IEnumerable<RankingCandidate> candidates, int size, IReadOnlySet<string>? excludedCodes = null, IReadOnlySet<string>? excludedCiks = null)
        {
            ArgumentNullException.ThrowIfNull(candidates);
            return
            [
                .. candidates
                    .Where(candidate => IsEligible(candidate, excludedCodes, excludedCiks))
                    .GroupBy(candidate => candidate.Cik.Length > 0 ? candidate.Cik : candidate.Code, StringComparer.Ordinal)
                    .Select(company =>
                    {
                        var held = company.OrderByDescending(candidate => candidate.Volume).ThenByDescending(candidate => candidate.Code, StringComparer.Ordinal).First();
                        return (Key: company.Key, Held: held, Value: company.Max(candidate => candidate.Value));
                    })
                    .OrderByDescending(company => company.Value)
                    .ThenBy(company => company.Key, StringComparer.Ordinal)
                    .Take(size)
                    .Select((company, index) => new RankedCompany(index + 1, company.Held.Code, company.Held.Cik, company.Held.Name, company.Held.Exchange, company.Held.Close, company.Held.Shares, company.Value)),
            ];
        }

        /// <summary>The second Friday of a month (the ranking, at its close) and the third (the rebalance).</summary>
        /// <param name="year">The year.</param>
        /// <param name="month">The month (3, 6, 9 or 12 for the quarterly schedule).</param>
        /// <returns>The ranking day and the rebalance day.</returns>
        public static (DateOnly Ranking, DateOnly Rebalance) QuarterDates(int year, int month)
        {
            var first = new DateOnly(year, month, 1);
            var firstFriday = first.AddDays(((int)DayOfWeek.Friday - (int)first.DayOfWeek + 7) % 7);
            return (firstFriday.AddDays(7), firstFriday.AddDays(14));
        }

        /// <summary>The ranking days (second Fridays of March, June, September and December) from one day to another, inclusive.</summary>
        /// <param name="from">The first day.</param>
        /// <param name="to">The last day.</param>
        /// <returns>The ranking days, in order.</returns>
        public static IEnumerable<DateOnly> RankingDays(DateOnly from, DateOnly to)
        {
            for (var year = from.Year; year <= to.Year; year++)
            {
                foreach (var month in new[] { 3, 6, 9, 12 })
                {
                    var day = QuarterDates(year, month).Ranking;
                    if (day >= from && day <= to)
                    {
                        yield return day;
                    }
                }
            }
        }

        /// <summary>The latest ranking day on or before a day.</summary>
        /// <param name="day">The day.</param>
        /// <returns>The ranking day.</returns>
        public static DateOnly LatestRankingDay(DateOnly day) => RankingDays(day.AddMonths(-4), day).Last();

        [GeneratedRegex(@"(\bL\.?\s?P\.?|\bLimited Partnership)\s*$", RegexOptions.IgnoreCase)]
        private static partial Regex Partnership();

        [GeneratedRegex(@"\b(ADR|ADS|American Depositary)\b", RegexOptions.IgnoreCase)]
        private static partial Regex Depositary();
    }
}
