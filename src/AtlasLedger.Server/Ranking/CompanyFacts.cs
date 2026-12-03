// <copyright file="CompanyFacts.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Runtime.CompilerServices;

    /// <summary>
    /// What the vendor's company data says about one listing: read once, used for every ranking day.
    /// </summary>
    /// <param name="Code">Its ticker.</param>
    /// <param name="Cik">The company's SEC CIK, without leading zeros (empty when the vendor has none).</param>
    /// <param name="Name">The company's name.</param>
    /// <param name="SecurityType">"Common Stock", "Depositary Receipt" (the vendor's ADR flag), or what the vendor says.</param>
    /// <param name="Country">The head office's country ("US" for the United States; empty when there is no address).</param>
    /// <param name="Exchange">The exchange it is listed on.</param>
    /// <param name="FirstClose">Its first close on record, or null when it has none.</param>
    /// <param name="Shares">Its shares outstanding by quarter, oldest first, as the vendor states them today.</param>
    /// <param name="Splits">Its splits, oldest first, one a day.</param>
    /// <param name="CurrentShares">The vendor's count of its shares today, in today's units, if it gives one.</param>
    public sealed record CompanyFacts(
        string Code,
        string Cik,
        string Name,
        string SecurityType,
        string Country,
        string Exchange,
        DateOnly? FirstClose,
        IReadOnlyList<ReportedShares> Shares,
        IReadOnlyList<ShareSplit> Splits,
        decimal? CurrentShares = null)
    {
        /// <summary>
        /// The counts as read, worked out once per instance (by reference: a copy made with <c>with</c> is a new instance and
        /// is worked out afresh; kept out of the record's own fields so its equality is unchanged).
        /// </summary>
        private static readonly ConditionalWeakTable<CompanyFacts, ReadCounts> Read = new();

        /// <summary>Gets the change between two counts treated as a jump (half, either way).</summary>
        public static decimal Jump => 1.5m;

        /// <summary>Gets how far from 1 a spin-off's ratio must be for a count to be read as restated for it (20%).</summary>
        public static double Distinct => 0.2;

        /// <summary>
        /// The reported counts, oldest first, each in today's units (after every split since), as read:
        /// <list type="bullet">
        /// <item><b>Restated or not, quarter by quarter.</b>  The vendor restates past counts for later splits, but not all
        /// of them (Honeywell's counts to March 2025 halved for its 1-for-2 reverse split of June 2026, the year after
        /// not; DuPont's 2021 divided by three for its 1-for-3 of June 2026, two quarters not), and some only through a day
        /// (Amphenol's March 2024 count restated for its June 2024 split, not its September 2026 one).  Each count is read
        /// as restated for none, some (the earliest first) or all of the splits after it, whichever makes the whole series
        /// smoothest (the fewest and smallest jumps, worked out exactly); the vendor's count today anchors the end.  Reading
        /// one quarter as restated through a different time from the one before must save more than a 10% jump (the vendor's real switches save a
        /// factor of 2 or 3; later splits multiplying out near 1 would otherwise be read either way).  A tie is read as
        /// restated, its practice.  Where a quarter's later splits multiply out within about 20% of 1 (a split and a
        /// reverse split that nearly cancel), the counts alone can't tell the readings apart; the reading may then be off
        /// by that factor, and the audit's check of jumps in today's units shows it.</item>
        /// <item><b>Spin-offs restated as splits.</b>  The vendor records some spin-offs as "splits" (AT&amp;T's 1.324 of
        /// April 11, 2022) and has multiplied the counts before them by the ratio, though a spin-off leaves the count as it
        /// was (EDGAR, December 2: AT&amp;T's counts read about a third high for two years).  Such a record is never applied
        /// (<see cref="ShareSplit.IsConfirmed"/>), but a count may be read as restated for it, in the same date order as the
        /// real splits, and is then divided by its ratio.  Only a ratio more than 20% from 1 is read that way: nearer 1
        /// (IBM's 1.046) the counts can't tell a restatement from a quarter's ordinary move, as with splits that nearly
        /// cancel, and the count is read as given.</item>
        /// <item><b>Outliers.</b>  Then a count that leaves its neighbours by half or more and comes straight back, the
        /// counts on either side agreeing, is replaced by the one before (the vendor's Brookfield, swinging between two
        /// companies' counts).  A real change (a merger, an issue) doesn't come back.</item>
        /// </list>
        /// </summary>
        /// <returns>The counts as used.</returns>
        public IReadOnlyList<ReportedShares> Counts() => this.ReadAll().Counts;

        /// <summary>The reported counts replaced as outliers, as the vendor gave them (for the audit).</summary>
        /// <returns>The replaced counts.</returns>
        public IReadOnlyList<ReportedShares> Outliers() => this.ReadAll().Outliers;

        /// <summary>
        /// The shares outstanding as last reported on or before a day, in that day's units: the latest quarter ending on or
        /// before it (<see cref="Counts"/>, in today's units) divided by every split after the day.  On a ranking day (the
        /// second Friday of the last month of a quarter) the latest quarter ended about ten weeks earlier and has been
        /// filed, and the current one hasn't ended: no look-ahead.  Zero when none was reported by then.
        /// </summary>
        /// <param name="day">The day.</param>
        /// <returns>The shares.</returns>
        public decimal SharesOn(DateOnly day)
        {
            var reported = this.Counts().Where(row => row.Date <= day).LastOrDefault();
            return reported is null ? 0m : reported.Shares / this.SplitsAfter(day);
        }

        /// <summary>
        /// Whether the count reported last before a split was read as already restated for it (for the audit).  For a
        /// record that isn't applied (a spin-off), whether the vendor's counts carried its ratio, divided back out.
        /// </summary>
        /// <param name="split">The split.</param>
        /// <returns>True if restated, or with no count before it.</returns>
        public bool IsRestatedFor(ShareSplit split)
        {
            ArgumentNullException.ThrowIfNull(split);
            var read = this.ReadAll();
            var index = read.Raw.FindLastIndex(row => row.Date < split.Date);
            return index < 0 || read.Restated[index].Contains(split.Date);
        }

        private static bool IsFar(decimal first, decimal second) => first > second * Jump || second > first * Jump;

        private static double Distance(decimal first, decimal second) => Math.Abs(Math.Log((double)(first / second)));

        /// <summary>The product of the confirmed splits after a day: what a count of that day is multiplied by to be in today's units.</summary>
        private decimal SplitsAfter(DateOnly day) =>
            this.Splits.DistinctBy(split => split.Date).Where(split => split.IsConfirmed && split.Date > day).Aggregate(1m, (product, split) => product * split.Ratio);

        private ReadCounts ReadAll() => Read.GetValue(this, facts => facts.Compute());

        private ReadCounts Compute()
        {
            var raw = this.Shares.Where(row => row.Shares > 0m).OrderBy(row => row.Date).DistinctBy(row => row.Date).ToList();
            if (raw.Count == 0)
            {
                return new ReadCounts(raw, [], [], []);
            }

            // Each count read as restated for its first k later split records (k = 0, as given, to all of them), in today's
            // units: the vendor restates "through" some day, so a count may carry an older later split and not a newer one
            // (Amphenol's March 2024 count: its June 2024 split, not its September 2026 one).  A real split not yet carried
            // multiplies the count; a spin-off recorded as a split and carried (AT&T's 1.324) divides it.
            var records = this.Splits.DistinctBy(split => split.Date)
                .Where(split => split.IsConfirmed || Math.Abs(Math.Log((double)split.Ratio)) > Math.Log(1 + Distinct))
                .OrderBy(split => split.Date)
                .ToList();
            var later = raw.Select(row => records.Where(split => split.Date > row.Date).ToList()).ToList();
            var options = raw.Select((row, index) => Enumerable.Range(0, later[index].Count + 1)
                .Select(applied => row.Shares
                    * later[index].Skip(applied).Where(split => split.IsConfirmed).Aggregate(1m, (product, split) => product * split.Ratio)
                    / later[index].Take(applied).Where(split => !split.IsConfirmed).Aggregate(1m, (product, split) => product * split.Ratio))
                .ToArray()).ToList();

            // The days a reading "restated through" could have been made: k applied means after the k-th later split and
            // before the next.  Reading the next quarter through a different time must save more than a 10% jump.
            (DateOnly After, DateOnly Before) Through(int index, int applied) =>
                (applied == 0 ? DateOnly.MinValue : later[index][applied - 1].Date, applied == later[index].Count ? DateOnly.MaxValue : later[index][applied].Date);
            bool Consistent(int first, int firstApplied, int second, int secondApplied)
            {
                var (a, b) = (Through(first, firstApplied), Through(second, secondApplied));
                return a.After < b.Before && b.After < a.Before;
            }

            const double Tie = 1e-9;      // a tie is read as restated, the vendor's practice
            const double Switch = 0.1;
            var cost = raw.Select((_, index) => new double[options[index].Length]).ToList();
            var from = raw.Select((_, index) => new int[options[index].Length]).ToList();
            for (var state = 0; state < options[0].Length; state++)
            {
                cost[0][state] = Tie * (options[0].Length - 1 - state);
            }

            for (var index = 1; index < raw.Count; index++)
            {
                for (var state = 0; state < options[index].Length; state++)
                {
                    var best = double.MaxValue;
                    for (var before = 0; before < options[index - 1].Length; before++)
                    {
                        var total = cost[index - 1][before] + Distance(options[index][state], options[index - 1][before]) + (Consistent(index - 1, before, index, state) ? 0 : Switch);
                        if (total < best)
                        {
                            (best, from[index][state]) = (total, before);
                        }
                    }

                    cost[index][state] = best + (Tie * (options[index].Length - 1 - state));
                }
            }

            var last = raw.Count - 1;
            var end = Enumerable.Range(0, options[last].Length)
                .MinBy(state => cost[last][state] + (this.CurrentShares is > 0m and { } today ? Distance(options[last][state], today) : 0));
            var states = new int[raw.Count];
            states[last] = end;
            for (var index = last; index > 0; index--)
            {
                states[index - 1] = from[index][states[index]];
            }

            var counts = new List<ReportedShares>(raw.Count);
            var outliers = new List<ReportedShares>();
            for (var index = 0; index < raw.Count; index++)
            {
                var shares = options[index][states[index]];
                decimal? next = index + 1 < raw.Count ? options[index + 1][states[index + 1]] : this.CurrentShares is > 0m ? this.CurrentShares : null;
                if (counts.Count > 0 && next is { } after && IsFar(shares, counts[^1].Shares) && IsFar(shares, after) && !IsFar(counts[^1].Shares, after))
                {
                    outliers.Add(raw[index]);
                    counts.Add(raw[index] with { Shares = counts[^1].Shares });
                    continue;
                }

                counts.Add(raw[index] with { Shares = shares });
            }

            return new ReadCounts(raw, [.. states.Select((applied, index) => later[index].Take(applied).Select(split => split.Date).ToHashSet())], counts, outliers);
        }

        /// <summary>The counts as given, the splits each was read as already restated for, the counts as used, the outliers.</summary>
        private sealed record ReadCounts(List<ReportedShares> Raw, List<HashSet<DateOnly>> Restated, List<ReportedShares> Counts, List<ReportedShares> Outliers);
    }
}
