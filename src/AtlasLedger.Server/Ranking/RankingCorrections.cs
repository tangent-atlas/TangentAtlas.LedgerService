// <copyright file="RankingCorrections.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// The published corrections to the vendor's data (December 1, 2026): each a fact the vendor can't give, with the
    /// company's own filing as its source, so the ranking stays a mechanical rule.  Kept short: a correction is added only
    /// when the quarterly audit finds an error a rule can't (counsel to approve the wording of the published list).
    /// </summary>
    public static class RankingCorrections
    {
        /// <summary>
        /// Gets the head offices the vendor's current address gets wrong for earlier days (it gives only today's, and the
        /// ranking would otherwise read it back to 2021).
        /// </summary>
        public static IReadOnlyList<CountryCorrection> Countries { get; } =
        [
            // Brookfield Asset Management (and, before December 2022, the Brookfield company that then traded as BAM): run
            // from Toronto until its first Form 10-K, filed March 18, 2025, gave New York as its principal executive offices.
            new("BAM", new DateOnly(2025, 3, 18), "Canada", "Brookfield Asset Management Ltd., Form 10-K for 2024 (CIK 1937926), filed 2025-03-18"),
        ];

        /// <summary>
        /// Gets the splits the vendor records wrongly or not at all.  Applied as recorded here, without the closes' check
        /// (a split on the day of a spin-off moves the price by neither alone).
        /// </summary>
        public static IReadOnlyList<SplitCorrection> Splits { get; } =
        [
            // Honeywell, June 29, 2026: the aerospace spin-off and a 1-for-2 reverse split the same morning, which the vendor
            // records as one "split" of 0.9535 (½ × 1.907); its counts carry the reverse split (634 million → 317 million).
            new("HON", new DateOnly(2026, 6, 29), 0.5m, "Honeywell press release, June 29, 2026 (spin-off completed; 1-for-2 reverse split effective); 10-Q for June 30, 2026: 316,940,010 shares"),
        ];

        /// <summary>A company's facts with any split corrections for its listing: added, replacing the vendor's record that day.</summary>
        /// <param name="company">The vendor's facts.</param>
        /// <returns>The facts as used.</returns>
        public static CompanyFacts Apply(CompanyFacts company)
        {
            ArgumentNullException.ThrowIfNull(company);
            var corrections = Splits.Where(correction => string.Equals(correction.Code, company.Code, StringComparison.OrdinalIgnoreCase)).ToList();
            if (corrections.Count == 0)
            {
                return company;
            }

            var days = corrections.Select(correction => correction.Date).ToHashSet();
            return company with
            {
                Splits =
                [
                    .. company.Splits.Where(split => !days.Contains(split.Date))
                        .Concat(corrections.Select(correction => new ShareSplit(correction.Date, correction.Ratio, Source: correction.Source)))
                        .OrderBy(split => split.Date),
                ],
            };
        }

        /// <summary>A listing's head office on a day: the correction's when one covers the day, else the vendor's.</summary>
        /// <param name="code">The listing.</param>
        /// <param name="vendorCountry">The vendor's country (today's).</param>
        /// <param name="day">The day.</param>
        /// <returns>The country.</returns>
        public static string CountryOn(string code, string vendorCountry, DateOnly day) =>
            Countries.FirstOrDefault(correction => string.Equals(correction.Code, code, StringComparison.OrdinalIgnoreCase) && day < correction.Before)?.Country ?? vendorCountry;
    }
}
