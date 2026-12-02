// <copyright file="CorporateActionAudit.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;

    /// <summary>
    /// Checks the ranking's treatment of corporate actions on the vendor's real data, company by company.
    /// <list type="bullet">
    /// <item>Every split: the company's value, shares as of the day × raw close, must not jump across it.  A real split
    /// leaves the value where the day's trading put it; a split applied wrongly moves it by the ratio.</item>
    /// <item>Every split the closes don't bear out (a spin-off or a bad record): named, and not applied.</item>
    /// <item>Every quarter-to-quarter jump in the share count by more than half, with no split behind it: named, to be
    /// looked into (a merger is a real one; a vendor error is not).</item>
    /// </list>
    /// </summary>
    public static class CorporateActionAudit
    {
        /// <summary>The largest move in a company's value across a split that a day's trading explains (25%).</summary>
        public const double MaximumDayMove = 0.25;

        /// <summary>The share count's quarter-to-quarter change that is looked into (half, either way).</summary>
        public const double ShareJump = 0.5;

        /// <summary>The day-to-day move in a company's value that is named (half, either way).</summary>
        public const double ValueJump = 0.5;

        /// <summary>
        /// The end-to-end check: the company's value, shares as of each day × that day's raw close, from day to day.  Any
        /// corporate action handled wrongly, or missing from the vendor's records, moves the value by its ratio overnight;
        /// a day's trading almost never moves a large company's value by half.
        /// </summary>
        /// <param name="company">The company's facts.</param>
        /// <param name="closes">Its raw closes, oldest first.</param>
        /// <returns>One line for each day the value moves by more than half.</returns>
        public static IReadOnlyList<string> AuditValues(CompanyFacts company, IReadOnlyList<RawClose> closes)
        {
            ArgumentNullException.ThrowIfNull(company);
            ArgumentNullException.ThrowIfNull(closes);
            var findings = new List<string>();
            for (var index = 1; index < closes.Count; index++)
            {
                var (earlier, later) = (closes[index - 1], closes[index]);
                var (sharesBefore, sharesAfter) = (company.SharesOn(earlier.Date), company.SharesOn(later.Date));
                if (sharesBefore <= 0m || sharesAfter <= 0m)
                {
                    continue;
                }

                // A day's trading moves a small company by half on its results (Snap, Netflix): only a move with the count
                // changing, or beyond threefold, is named.
                var move = (double)(sharesAfter * later.Close / (sharesBefore * earlier.Close));
                var named = sharesAfter != sharesBefore ? move > 1 + ValueJump || move < 1 / (1 + ValueJump) : move > 3 || move < 1.0 / 3;
                if (named)
                {
                    findings.Add(string.Create(CultureInfo.InvariantCulture, $"{company.Code,-6} {later.Date:yyyy-MM-dd} the value moves {move:0.###}× overnight (close {earlier.Close:0.####} → {later.Close:0.####}, shares {sharesBefore:N0} → {sharesAfter:N0}): WRONG unless the company really moved that much."));
                }
            }

            return findings;
        }

        /// <summary>Audits one company's splits and share counts from a day on.</summary>
        /// <param name="company">The company's facts.</param>
        /// <param name="from">The first day looked at.</param>
        /// <returns>One line for each finding; none when all is well.</returns>
        public static IReadOnlyList<string> Audit(CompanyFacts company, DateOnly from)
        {
            ArgumentNullException.ThrowIfNull(company);
            var findings = new List<string>();
            foreach (var split in company.Splits.Where(split => split.Date >= from))
            {
                var label = string.Create(CultureInfo.InvariantCulture, $"{company.Code,-6} {split.Date:yyyy-MM-dd} split {split.Ratio:0.####}");
                if (split.Source is not null)
                {
                    continue;   // from the corrections list, with its source: the closes can't bear out a split on a spin-off's day
                }

                if (split.PriceRatio is not { } moved)
                {
                    findings.Add($"{label}: no closes around it; taken as recorded.");
                    continue;
                }

                if (!split.IsSimple)
                {
                    findings.Add(string.Create(CultureInfo.InvariantCulture, $"{label}: not a simple ratio, so a spin-off (or one recorded with a split); NOT applied."));
                    continue;
                }

                if (!split.IsConfirmed)
                {
                    findings.Add(string.Create(CultureInfo.InvariantCulture, $"{label}: the price moved {moved:0.####}×, not the ratio; NOT applied (a spin-off or a bad record?)."));
                    continue;
                }

                var before = company.SharesOn(split.Date.AddDays(-1));
                var after = company.SharesOn(split.Date);
                if (before <= 0m || after <= 0m)
                {
                    continue;
                }

                // Value after ÷ value before = (shares after ÷ shares before) × (close after ÷ close before).
                var valueMove = (double)(after / before / moved);
                if (Math.Abs(Math.Log(valueMove)) > Math.Log(1 + MaximumDayMove))
                {
                    findings.Add(string.Create(CultureInfo.InvariantCulture, $"{label}: the value moves {valueMove:0.###}× across it (restated {company.IsRestatedFor(split)}): WRONG."));
                }
            }

            foreach (var outlier in company.Outliers().Where(row => row.Date >= from))
            {
                findings.Add(string.Create(CultureInfo.InvariantCulture, $"{company.Code,-6} shares {outlier.Date:yyyy-MM-dd} {outlier.Shares:N0}: left its neighbours and came back; the count before it used."));
            }

            var shares = company.Counts().ToList();
            for (var index = 1; index < shares.Count; index++)
            {
                var (earlier, later) = (shares[index - 1], shares[index]);
                if (later.Date < from)
                {
                    continue;
                }

                // Both in today's units: a split between them is already accounted for.
                var change = (double)(later.Shares / earlier.Shares);
                if (change > 1 + ShareJump || change < 1 / (1 + ShareJump))
                {
                    findings.Add(string.Create(CultureInfo.InvariantCulture, $"{company.Code,-6} shares in today's units {earlier.Date:yyyy-MM-dd} {earlier.Shares:N0} → {later.Date:yyyy-MM-dd} {later.Shares:N0} ({change:0.###}×): look into it (a merger or an issue is real)."));
                }
            }

            return findings;
        }
    }
}
