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

        /// <summary>
        /// The reported counts, oldest first, each in today's units (after every split since), as read:
        /// <list type="bullet">
        /// <item><b>Restated or not, quarter by quarter.</b>  The vendor restates past counts for later splits, but not all
        /// of them (Honeywell's counts to March 2025 halved for its 1-for-2 reverse split of June 2026, the year after
        /// not; DuPont's 2021 divided by three for its 1-for-3 of June 2026, two quarters not).  Each count is read either
        /// way, as given (then multiplied by the splits since) or as already restated, whichever makes the whole series
        /// smoothest (the fewest and smallest jumps, worked out exactly); the vendor's count today anchors the end.  Reading
        /// one quarter differently from the one before must save more than a 10% jump (the vendor's real switches save a
        /// factor of 2 or 3; later splits multiplying out near 1 would otherwise be read either way).  A tie is read as
        /// restated, its practice.  Where a quarter's later splits multiply out within about 20% of 1 (a split and a
        /// reverse split that nearly cancel), the counts alone can't tell the readings apart; the reading may then be off
        /// by that factor, and the audit's check of jumps in today's units shows it.</item>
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

        /// <summary>Whether the count reported last before a split was read as already restated for it (for the audit).</summary>
        /// <param name="split">The split.</param>
        /// <returns>True if restated, or with no count before it.</returns>
        public bool IsRestatedFor(ShareSplit split)
        {
            ArgumentNullException.ThrowIfNull(split);
            var read = this.ReadAll();
            var index = read.Raw.FindLastIndex(row => row.Date < split.Date);
            return index < 0 || read.Restated[index];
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

            // Each count two ways, in today's units: [0] as given (its own day's units), [1] as already restated.
            var options = raw.Select(row => new[] { row.Shares * this.SplitsAfter(row.Date), row.Shares }).ToList();
            const double Tie = 1e-9;      // a tie is read as restated
            const double Switch = 0.1;    // reading the next quarter the other way must save more than a 10% jump
            var cost = new double[raw.Count, 2];
            var from = new int[raw.Count, 2];
            for (var state = 0; state < 2; state++)
            {
                cost[0, state] = state == 0 ? Tie : 0;
            }

            for (var index = 1; index < raw.Count; index++)
            {
                for (var state = 0; state < 2; state++)
                {
                    var best = double.MaxValue;
                    for (var before = 0; before < 2; before++)
                    {
                        var switches = state != before && options[index][0] != options[index][1] && options[index - 1][0] != options[index - 1][1];
                        var total = cost[index - 1, before] + Distance(options[index][state], options[index - 1][before]) + (switches ? Switch : 0);
                        if (total < best)
                        {
                            (best, from[index, state]) = (total, before);
                        }
                    }

                    cost[index, state] = best + (state == 0 ? Tie : 0);
                }
            }

            var last = raw.Count - 1;
            var end = this.CurrentShares is > 0m && this.CurrentShares is { } today
                ? (cost[last, 0] + Distance(options[last][0], today) < cost[last, 1] + Distance(options[last][1], today) ? 0 : 1)
                : (cost[last, 0] < cost[last, 1] ? 0 : 1);
            var states = new int[raw.Count];
            states[last] = end;
            for (var index = last; index > 0; index--)
            {
                states[index - 1] = from[index, states[index]];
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

            return new ReadCounts(raw, [.. states.Select(state => state == 1)], counts, outliers);
        }

        private sealed record ReadCounts(List<ReportedShares> Raw, List<bool> Restated, List<ReportedShares> Counts, List<ReportedShares> Outliers);
    }
}
