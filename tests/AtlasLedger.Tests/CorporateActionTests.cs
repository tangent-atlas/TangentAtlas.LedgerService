// <copyright file="CorporateActionTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// Corporate actions in the ranking's market values: shares as of the day × the raw close.  The vendor restates past
    /// share counts for later splits but never past closes (EODHD's methodology; Sandisk's 8-for-1 split of November 20,
    /// 2026), may record a split it didn't restate the counts for, may record a split that never happened (a spin-off),
    /// and may record one twice.  Whatever it does, a day's value must be the company's real value that day, and a later
    /// split must never change an earlier ranking.
    /// </summary>
    public class CorporateActionTests
    {
        private static readonly DateOnly Q1 = new(2026, 3, 31);
        private static readonly DateOnly Q2 = new(2026, 6, 30);
        private static readonly DateOnly Q3 = new(2026, 9, 30);

        [Fact]
        public void ARestatedCountIsDividedBySplitsAfterTheDayOnly()
        {
            // Sandisk as EODHD states it after its 8-for-1 split: every count in post-split units.
            var sandisk = Company([(Q2, 1_240_000_000m), (Q3, 1_232_000_000m)], new ShareSplit(new DateOnly(2026, 11, 20), 8m, 8.1m));

            Assert.Equal(155_000_000m, sandisk.SharesOn(new DateOnly(2026, 9, 11)));        // before it: that day's units
            Assert.Equal(154_000_000m, sandisk.SharesOn(new DateOnly(2026, 11, 19)));       // the day before
            Assert.Equal(1_232_000_000m, sandisk.SharesOn(new DateOnly(2026, 11, 20)));     // its own day: the close is split
            Assert.Equal(1_232_000_000m, sandisk.SharesOn(new DateOnly(2026, 12, 11)));
            Assert.True(sandisk.IsRestatedFor(sandisk.Splits[0]));                           // no count after it to compare: the vendor's word
        }

        [Fact]
        public void ACountTheVendorDidntRestateIsMultipliedBySplitsBetweenTheQuarterAndTheDay()
        {
            // As reported, in each quarter's own units: 100 million, then 400 million after a 4-for-1 split on August 3.
            var company = Company([(Q2, 100_000_000m), (Q3, 400_000_000m)], new ShareSplit(new DateOnly(2026, 8, 3), 4m, 3.9m));

            Assert.False(company.IsRestatedFor(company.Splits[0]));
            Assert.Equal(100_000_000m, company.SharesOn(new DateOnly(2026, 7, 31)));
            Assert.Equal(400_000_000m, company.SharesOn(new DateOnly(2026, 8, 3)));    // the June count, in the new units
            Assert.Equal(400_000_000m, company.SharesOn(new DateOnly(2026, 9, 11)));
            Assert.Equal(400_000_000m, company.SharesOn(new DateOnly(2026, 12, 11)));
        }

        [Fact]
        public void AReverseSplitWorksTheSameWay()
        {
            // General Electric's 1-for-8 of August 2, 2021, restated: 1.1 billion today was 8.8 billion before it.
            var ge = Company([(new DateOnly(2021, 6, 30), 1_100_000_000m), (new DateOnly(2021, 9, 30), 1_098_000_000m)], new ShareSplit(new DateOnly(2021, 8, 2), 0.125m, 0.124m));

            Assert.Equal(8_800_000_000m, ge.SharesOn(new DateOnly(2021, 7, 30)));
            Assert.Equal(1_100_000_000m, ge.SharesOn(new DateOnly(2021, 8, 2)));
        }

        [Fact]
        public void SeveralSplitsAfterTheDayAllDivide()
        {
            // NVIDIA: 4-for-1 on July 20, 2021 and 10-for-1 on June 10, 2024; EODHD states 2021's count in today's units.
            var nvidia = Company(
                [(new DateOnly(2021, 5, 2), 24_960_000_000m), (new DateOnly(2022, 5, 1), 25_000_000_000m), (new DateOnly(2024, 4, 28), 24_600_000_000m)],
                new ShareSplit(new DateOnly(2021, 7, 20), 4m, 4.02m),
                new ShareSplit(new DateOnly(2024, 6, 10), 10m, 9.97m));

            Assert.Equal(624_000_000m, nvidia.SharesOn(new DateOnly(2021, 6, 11)));      // ÷ 40
            Assert.Equal(2_500_000_000m, nvidia.SharesOn(new DateOnly(2022, 6, 10)));    // ÷ 10
            Assert.Equal(24_600_000_000m, nvidia.SharesOn(new DateOnly(2024, 6, 14)));
        }

        [Fact]
        public void ASplitTheClosesDontBearOutIsNotApplied()
        {
            // A spin-off recorded as a "split" of 1.05: the parent's close barely moved, so no share count changes.
            var spinOff = new ShareSplit(new DateOnly(2026, 4, 1), 1.05m, 1.004m);
            var parent = Company([(Q1, 500_000_000m), (Q2, 501_000_000m)], spinOff);

            Assert.False(spinOff.IsConfirmed);
            Assert.Equal(500_000_000m, parent.SharesOn(new DateOnly(2026, 3, 31)));
            Assert.True(new ShareSplit(new DateOnly(2026, 4, 1), 2m, 1.98m).IsConfirmed);
            Assert.True(new ShareSplit(new DateOnly(2026, 4, 1), 0.1m, 0.101m).IsConfirmed);
            Assert.False(new ShareSplit(new DateOnly(2026, 4, 1), 10m, 0.97m).IsConfirmed);   // a bad record
            Assert.True(new ShareSplit(new DateOnly(2026, 4, 1), 3m).IsConfirmed);              // no closes: as recorded
        }

        [Fact]
        public void TheVendorsSplitRecordsAreReadOnceADayInEitherNotation()
        {
            using var rows = JsonDocument.Parse("""
                [
                  { "date": "2024-06-10", "split": "10.000000/1.000000" },
                  { "date": "2024-06-10", "split": "10.000000/1.000000" },
                  { "date": "2021-08-02", "split": "1.000000/8.000000" },
                  { "date": "2020-01-02", "split": "1.000000/1.000000" },
                  { "date": "2019-05-01", "split": "3:2" },
                  { "date": "NA", "split": "2/1" },
                  { "date": "2018-01-01", "split": "nonsense" }
                ]
                """);

            var splits = EodhdRankingSource.ParseSplits(rows.RootElement);

            Assert.Equal(
                [new ShareSplit(new DateOnly(2019, 5, 1), 1.5m), new ShareSplit(new DateOnly(2021, 8, 2), 0.125m), new ShareSplit(new DateOnly(2024, 6, 10), 10m)],
                splits);
            Assert.Empty(EodhdRankingSource.ParseSplits(JsonElement.Parse("""{ "message": "Split data not found" }""")));
        }

        [Fact]
        public void ThePriceMoveIsReadFromTheClosesAroundTheSplit()
        {
            // Invented closes (licensed prices never go into this public repository): an 8-for-1 the closes bear out.
            using var bars = JsonDocument.Parse("""
                [
                  { "date": "2026-11-18", "close": 400.00 },
                  { "date": "2026-11-19", "close": 408.00 },
                  { "date": "2026-11-20", "close": 51.00 },
                  { "date": "2026-11-23", "close": 50.00 }
                ]
                """);

            Assert.Equal(408.00m / 51.00m, EodhdRankingSource.PriceRatio(bars.RootElement, new DateOnly(2026, 11, 20)));
            Assert.Equal(408.00m / 51.00m, EodhdRankingSource.PriceRatio(bars.RootElement, new DateOnly(2026, 11, 20)));
            Assert.Null(EodhdRankingSource.PriceRatio(bars.RootElement, new DateOnly(2026, 11, 18)));   // nothing before it
            Assert.Null(EodhdRankingSource.PriceRatio(default, new DateOnly(2026, 11, 20)));
        }

        /// <summary>
        /// The property everything rests on: for many companies with random share histories and splits (forward and
        /// reverse, several in a row, one on a quarter's end), every way the vendor may state its counts gives the real
        /// count on every day: restated as of an earlier query (later splits not yet known), restated as of today, not
        /// restated at all, and with a duplicate record.  So a later split never changes an earlier ranking.
        /// </summary>
        [Fact]
        public void EveryWayTheVendorStatesTheCountsGivesTheRealCountOnEveryDay()
        {
            var random = new Random(20261201);
            decimal[] ratios = [2m, 3m, 4m, 5m, 10m, 20m, 50m, 1.5m, 0.5m, 0.125m, 0.1m];
            decimal[] spinOffRatios = [1.253m, 1.272m, 1.281m, 1.324m, 1.973m];
            var checkedDays = 0;
            for (var trial = 0; trial < 400; trial++)
            {
                // The real company: a count at each quarter's end in that day's units, moving a few percent a quarter.
                var quarters = Enumerable.Range(0, 24).Select(index => new DateOnly(2021, 3, 31).AddMonths(3 * index)).Select(day => new DateOnly(day.Year, day.Month, DateTime.DaysInMonth(day.Year, day.Month))).ToList();
                var splits = Enumerable.Range(0, random.Next(0, 4))
                    .Select(_ => new ShareSplit(new DateOnly(2021, 4, 1).AddDays(random.Next(0, 2000)), ratios[random.Next(ratios.Length)]))
                    .DistinctBy(split => split.Date)
                    .OrderBy(split => split.Date)
                    .ToList();
                if (random.Next(4) == 0 && splits.Count > 0)
                {
                    splits[0] = splits[0] with { Date = quarters[random.Next(quarters.Count)].AddDays(1) };   // the day after a quarter's end
                    splits = [.. splits.DistinctBy(split => split.Date).OrderBy(split => split.Date)];
                }

                // A spin-off the vendor records as a "split" (never applied: the count doesn't change), now and then.
                var spinOffs = random.Next(3) == 0 ? [new ShareSplit(new DateOnly(2021, 4, 1).AddDays(random.Next(0, 2000)), spinOffRatios[random.Next(spinOffRatios.Length)])] : new List<ShareSplit>();
                var records = splits.Concat(spinOffs).DistinctBy(split => split.Date).OrderBy(split => split.Date).ToList();
                splits = [.. records.Where(split => split.IsSimple)];
                if (Indistinct(records))
                {
                    continue;   // later records that multiply out within 20% of 1 can't be told from a quarter's own moves
                }

                var raw = new List<ReportedShares>();
                var count = 1_000_000_000m;
                foreach (var quarter in quarters)
                {
                    count *= Factor(splits, raw.Count == 0 ? DateOnly.MinValue : raw[^1].Date, quarter);
                    count *= 1m + ((decimal)random.Next(-40, 41) / 1000m);
                    count = Math.Round(count, 0);
                    raw.Add(new ReportedShares(quarter, count));
                }

                var queried = new DateOnly(2021, 4, 1).AddDays(random.Next(300, 2200));
                var withEvidence = records.Select(split => split with { PriceRatio = split.Ratio * (1m + ((decimal)random.Next(-30, 31) / 1000m)) }).ToList();
                var views = new[]
                {
                    Restated(raw, withEvidence, DateOnly.MaxValue),          // today: every split (and spin-off) known and restated
                    Restated(raw, withEvidence, queried),                    // an earlier query: later splits not yet happened
                    new CompanyFacts("X", "1", "X", "Common Stock", "US", "NYSE", null, raw, withEvidence, raw[^1].Shares * Factor(splits, raw[^1].Date, DateOnly.MaxValue)),   // as reported
                    Restated(raw, withEvidence, DateOnly.MaxValue),          // a split recorded twice: applied once
                    Mixed(raw, withEvidence, random),                        // restated for some quarters, not others
                    Through(raw, withEvidence, random),                      // restated through a day: older records, not newer
                };
                views[3] = views[3] with { Splits = [.. withEvidence, .. withEvidence.Take(1)] };

                for (var day = new DateOnly(2021, 4, 1); day < new DateOnly(2027, 1, 1); day = day.AddDays(random.Next(1, 25)))
                {
                    var latest = raw.Where(row => row.Date <= day).LastOrDefault();
                    if (latest is null)
                    {
                        continue;
                    }

                    var real = latest.Shares * Factor(splits, latest.Date, day);
                    foreach (var view in views)
                    {
                        if (view == views[1] && day >= queried)
                        {
                            continue;   // that query knew nothing after its own day
                        }

                        Assert.True(Math.Round(real, 6) == Math.Round(view.SharesOn(day), 6), $"trial {trial}, view {Array.IndexOf(views, view)}, {day:yyyy-MM-dd}: {view.SharesOn(day)}, not {real}");
                    }

                    checkedDays++;
                }
            }

            Assert.True(checkedDays > 10_000, $"{checkedDays} days checked");
        }

        [Fact]
        public void TwoSplitsInOneQuarterAreJudgedTogether()
        {
            // As reported, never restated: 1-for-8 on July 1 and 4-for-1 on August 2, so the count halves over the quarter.
            var company = Company(
                [(Q2, 1_000_000_000m), (Q3, 500_000_000m)],
                new ShareSplit(new DateOnly(2026, 7, 1), 0.125m, 0.127m),
                new ShareSplit(new DateOnly(2026, 8, 2), 4m, 3.95m));

            Assert.False(company.IsRestatedFor(company.Splits[0]));
            Assert.Equal(125_000_000m, company.SharesOn(new DateOnly(2026, 7, 15)));
            Assert.Equal(500_000_000m, company.SharesOn(new DateOnly(2026, 9, 11)));
        }

        /// <summary>
        /// A split after the last reported count: the vendor's count today decides.  Without it, the vendor's practice (it
        /// restates) is taken; a wrong guess there would scale everything before the split by its ratio, smoothly, so no
        /// day-to-day check could see it; that is why the count today is asked for.
        /// </summary>
        [Fact]
        public void ASplitAfterTheLastCountIsDecidedByTheCountToday()
        {
            var split = new ShareSplit(new DateOnly(2026, 11, 20), 8m, 8m);
            var unrestated = Company([(Q2, 100_000_000m), (Q3, 101_000_000m)], split) with { CurrentShares = 808_000_000m };
            var restated = Company([(Q2, 800_000_000m), (Q3, 808_000_000m)], split) with { CurrentShares = 808_000_000m };

            Assert.False(unrestated.IsRestatedFor(split));
            Assert.True(restated.IsRestatedFor(split));
            Assert.Equal(101_000_000m, unrestated.SharesOn(new DateOnly(2026, 11, 19)));
            Assert.Equal(101_000_000m, restated.SharesOn(new DateOnly(2026, 11, 19)));
            Assert.Equal(808_000_000m, unrestated.SharesOn(new DateOnly(2026, 11, 20)));
            Assert.Equal(808_000_000m, restated.SharesOn(new DateOnly(2026, 11, 20)));
            Assert.True((unrestated with { CurrentShares = null }).IsRestatedFor(split));   // nothing to compare: the vendor's practice
        }

        [Fact]
        public void TheAuditFindsASplitTheVendorRestatedButNeverRecorded()
        {
            // Sandisk as it would look with the split missing from the split table: the counts restated, the close falling 8×.
            var sandisk = Company([(Q2, 1_240_000_000m), (Q3, 1_232_000_000m)]);
            RawClose[] closes = [new(new DateOnly(2026, 11, 19), 408.00m), new(new DateOnly(2026, 11, 20), 51.00m), new(new DateOnly(2026, 11, 23), 50.00m)];   // invented closes

            var findings = CorporateActionAudit.AuditValues(sandisk, closes);

            Assert.Single(findings);
            Assert.Contains("2026-11-20", findings[0], StringComparison.Ordinal);

            var recorded = sandisk with { Splits = [new ShareSplit(new DateOnly(2026, 11, 20), 8m, 408.00m / 51.00m)] };
            Assert.Empty(CorporateActionAudit.AuditValues(recorded, closes));
            Assert.Empty(CorporateActionAudit.Audit(recorded, new DateOnly(2021, 1, 1)));
        }

        [Fact]
        public void ASpinOffRecordedAsASplitIsNotAppliedThoughThePriceMovedByItsRatio()
        {
            // AT&T, April 11, 2022 (Warner Bros. Discovery): "1.324", the price down by 1.23; the count didn't change.
            var spinOff = new ShareSplit(new DateOnly(2022, 4, 11), 1.324m, 1.2298m);
            var att = Company([(new DateOnly(2021, 12, 31), 7_140_000_000m), (new DateOnly(2022, 3, 31), 7_160_000_000m), (new DateOnly(2022, 6, 30), 7_150_000_000m)], spinOff);

            Assert.False(spinOff.IsSimple);
            Assert.False(spinOff.IsConfirmed);
            Assert.Equal(7_160_000_000m, att.SharesOn(new DateOnly(2022, 4, 8)));   // not divided by 1.324
            Assert.Contains("spin-off", Assert.Single(CorporateActionAudit.Audit(att, new DateOnly(2021, 1, 1))), StringComparison.Ordinal);

            // Honeywell, June 29, 2026: the aerospace spin-off and a 1-for-2 reverse split recorded as one "0.9535".
            Assert.False(new ShareSplit(new DateOnly(2026, 6, 29), 0.9535m, 1.0194m).IsConfirmed);

            // Real splits are simple ratios, whatever their size.
            decimal[] real = [2m, 3m, 4m, 5m, 10m, 15m, 20m, 25m, 50m, 1.5m, 0.5m, 0.125m, 0.1m, 1.25m];
            Assert.All(real, ratio => Assert.True(new ShareSplit(new DateOnly(2024, 1, 2), ratio).IsSimple, $"{ratio}"));
            decimal[] spinOffs = [1.324m, 1.046m, 1.048m, 1.281m, 1.253m, 1.196m, 1.128m, 1.973m, 1.323m, 1.025m, 1.272m, 1.067m, 1.241m, 1.061m, 1.057m, 1.028m, 0.9535m];
            Assert.All(spinOffs, ratio => Assert.False(new ShareSplit(new DateOnly(2024, 1, 2), ratio).IsSimple, $"{ratio}"));
        }

        [Fact]
        public void CountsTheVendorRestatedForASpinOffAreDividedBackOut()
        {
            // AT&T's shape (EDGAR, December 2, 2026): the vendor multiplied its counts before April 11, 2022 by the
            // spin-off's "1.324"; the SEC's counts show no such change (made-up counts, the vendor's shape).
            var spinOff = new ShareSplit(new DateOnly(2022, 4, 11), 1.324m, 1.2298m);
            (DateOnly Date, decimal Real)[] real =
            [
                (new DateOnly(2020, 12, 31), 7_130_000_000m),
                (new DateOnly(2021, 3, 31), 7_140_000_000m),
                (new DateOnly(2021, 6, 30), 7_140_000_000m),
                (new DateOnly(2021, 9, 30), 7_140_000_000m),
                (new DateOnly(2021, 12, 31), 7_140_000_000m),
                (new DateOnly(2022, 3, 31), 7_160_000_000m),
                (new DateOnly(2022, 6, 30), 7_150_000_000m),
                (new DateOnly(2022, 9, 30), 7_130_000_000m),
                (new DateOnly(2022, 12, 31), 7_130_000_000m),
            ];
            var att = Company([.. real.Select(row => (row.Date, row.Date < spinOff.Date ? row.Real * spinOff.Ratio : row.Real))], spinOff);

            Assert.Equal(7_140_000_000m, att.SharesOn(new DateOnly(2021, 6, 11)));
            Assert.Equal(7_160_000_000m, att.SharesOn(new DateOnly(2022, 6, 10)));
            Assert.Equal(7_150_000_000m, att.SharesOn(new DateOnly(2022, 9, 9)));
            Assert.True(att.IsRestatedFor(spinOff));   // carried, and divided back out
            Assert.Empty(att.Outliers());

            // The counts as the SEC has them (not restated) are read as given.
            var asGiven = Company([.. real.Select(row => (row.Date, row.Real))], spinOff);
            Assert.Equal(7_140_000_000m, asGiven.SharesOn(new DateOnly(2021, 6, 11)));
            Assert.False(asGiven.IsRestatedFor(spinOff));
        }

        [Fact]
        public void ASmallSpinOffRatioIsNotTakenForAQuartersOrdinaryMove()
        {
            // IBM's "1.046" (Kyndryl, November 4, 2021), the counts as given, the quarter across it up 3% on an issue.
            var spinOff = new ShareSplit(new DateOnly(2021, 11, 4), 1.046m, 1.04m);
            var company = Company([(new DateOnly(2021, 6, 30), 896_000_000m), (new DateOnly(2021, 9, 30), 897_000_000m), (new DateOnly(2021, 12, 31), 924_000_000m), (new DateOnly(2022, 3, 31), 925_000_000m)], spinOff);

            Assert.Equal(897_000_000m, company.SharesOn(new DateOnly(2021, 12, 10)));
            Assert.False(company.IsRestatedFor(spinOff));
        }

        [Fact]
        public void ACountThatLeavesItsNeighboursAndComesBackIsReplaced()
        {
            // Brookfield as the vendor gave it: swinging between two companies' counts.
            var brookfield = Company(
            [
                (new DateOnly(2021, 6, 30), 1_550_000_000m),
                (new DateOnly(2021, 9, 30), 402_725_500m),
                (new DateOnly(2021, 12, 31), 1_612_400_000m),
                (new DateOnly(2022, 3, 31), 1_615_000_000m),
            ]);
            Assert.Equal(1_550_000_000m, brookfield.SharesOn(new DateOnly(2021, 12, 10)));
            Assert.Equal([new ReportedShares(new DateOnly(2021, 9, 30), 402_725_500m)], brookfield.Outliers());

            // Honeywell's March 2025, halved alone.
            var honeywell = Company([(new DateOnly(2024, 12, 31), 650_000_000m), (new DateOnly(2025, 3, 31), 325_850_000m), (new DateOnly(2025, 6, 30), 640_900_000m)]);
            Assert.Equal(650_000_000m, honeywell.SharesOn(new DateOnly(2025, 6, 13)));

            // The latest count is judged against the vendor's count today.
            var latest = Company([(Q2, 640_000_000m), (Q3, 320_000_000m)]) with { CurrentShares = 638_000_000m };
            Assert.Equal(640_000_000m, latest.SharesOn(new DateOnly(2026, 11, 2)));

            // A real change doesn't come back (Apollo and Athene, 2022), and a split explains a jump that does.
            var apollo = Company([(new DateOnly(2021, 12, 31), 245_554_000m), (new DateOnly(2022, 3, 31), 586_495_900m), (new DateOnly(2022, 6, 30), 590_000_000m)]);
            Assert.Equal(586_495_900m, apollo.SharesOn(new DateOnly(2022, 6, 10)));
            Assert.Empty(apollo.Outliers());
            var splitAndBack = Company(
                [(Q1, 100_000_000m), (Q2, 400_000_000m), (Q3, 100_000_000m)],
                new ShareSplit(new DateOnly(2026, 5, 1), 4m, 4m),
                new ShareSplit(new DateOnly(2026, 8, 3), 0.25m, 0.25m));
            Assert.Empty(splitAndBack.Outliers());
        }

        [Fact]
        public void CountsRestatedForSomeQuartersAndNotOthersAreReadQuarterByQuarter()
        {
            // Honeywell as EODHD gives it (December 1, 2026): its 1-for-2 reverse split of June 29, 2026 (added by the
            // corrections list) restated into the counts to March 2025 but not those from June 2025 to March 2026.
            var vendor = new CompanyFacts(
                "HON",
                "773840",
                "Honeywell International Inc",
                "Common Stock",
                "United States",
                "NASDAQ",
                new DateOnly(1985, 1, 2),
                [
                    new(new DateOnly(2024, 9, 30), 325_200_000m),
                    new(new DateOnly(2024, 12, 31), 325_000_000m),
                    new(new DateOnly(2025, 3, 31), 325_850_000m),
                    new(new DateOnly(2025, 6, 30), 640_900_000m),
                    new(new DateOnly(2025, 12, 31), 636_000_000m),
                    new(new DateOnly(2026, 3, 31), 638_400_000m),
                    new(new DateOnly(2026, 6, 30), 319_000_000m),
                ],
                [new ShareSplit(new DateOnly(2026, 6, 29), 0.9535m, 1.0194m)],
                316_940_010m);
            var honeywell = RankingCorrections.Apply(vendor);

            Assert.Equal((new DateOnly(2026, 6, 29), 0.5m), (Assert.Single(honeywell.Splits).Date, honeywell.Splits[0].Ratio));   // the vendor's 0.9535 replaced
            Assert.NotNull(honeywell.Splits[0].Source);
            Assert.Equal(650_400_000m, honeywell.SharesOn(new DateOnly(2024, 12, 13)));            // restated: × 2
            Assert.Equal(651_700_000m, honeywell.SharesOn(new DateOnly(2025, 6, 13)));
            Assert.Equal(638_400_000m, honeywell.SharesOn(new DateOnly(2026, 6, 12)));            // as given
            Assert.Equal(319_200_000m, honeywell.SharesOn(new DateOnly(2026, 6, 29)));            // the split, before the next report
            Assert.Equal(319_000_000m, honeywell.SharesOn(new DateOnly(2026, 9, 11)));
            var findings = CorporateActionAudit.Audit(honeywell, new DateOnly(2021, 1, 1));
            Assert.True(findings.Count == 0, string.Join(" | ", findings));

            // DuPont: its 1-for-3 of June 24, 2026 restated into March and December 2021, not June and September.
            var dupont = Company(
                [(new DateOnly(2021, 3, 31), 202_100_000m), (new DateOnly(2021, 6, 30), 531_200_000m), (new DateOnly(2021, 9, 30), 523_100_000m), (new DateOnly(2021, 12, 31), 172_600_000m)],
                new ShareSplit(new DateOnly(2026, 6, 24), 1m / 3m, 0.3386m));
            Assert.True(dupont.Splits[0].IsConfirmed);
            Assert.Equal(531_200_000m, dupont.SharesOn(new DateOnly(2021, 9, 10)));
            Assert.Equal(172_600_000m * 3m, dupont.SharesOn(new DateOnly(2021, 12, 31)), 0);
            Assert.Equal(202_100_000m * 3m, dupont.SharesOn(new DateOnly(2021, 4, 1)), 0);
        }

        [Fact]
        public void ACountRestatedForAnOlderSplitButNotANewerOneIsReadThroughThatDay()
        {
            // Amphenol's shape (December 2, 2026): 2-for-1 on June 12, 2024 and again on September 3, 2026; EODHD's counts
            // before June 2024 carry the first split and not the second (made-up counts, the vendor's shape).
            ShareSplit[] splits = [new(new DateOnly(2024, 6, 12), 2m, 1.96m), new(new DateOnly(2026, 9, 3), 2m, 1.95m)];
            var amphenol = new CompanyFacts(
                "APH",
                "820313",
                "Amphenol Corp",
                "Common Stock",
                "United States",
                "NYSE",
                new DateOnly(1991, 11, 8),
                [
                    new(new DateOnly(2023, 12, 31), 1_200_000_000m),   // restated for June 2024 only
                    new(new DateOnly(2024, 3, 31), 1_204_000_000m),
                    new(new DateOnly(2024, 6, 30), 1_206_000_000m),    // as given, after the first split
                    new(new DateOnly(2025, 6, 30), 1_210_000_000m),
                    new(new DateOnly(2026, 6, 30), 1_215_000_000m),
                    new(new DateOnly(2026, 9, 30), 2_430_000_000m),    // after the second
                ],
                splits,
                2_432_000_000m);

            Assert.Equal(600_000_000m, amphenol.SharesOn(new DateOnly(2024, 3, 15)));      // December's, the real count then
            Assert.Equal(602_000_000m, amphenol.SharesOn(new DateOnly(2024, 4, 15)));      // March's
            Assert.Equal(1_204_000_000m, amphenol.SharesOn(new DateOnly(2024, 6, 28)));    // after the June split
            Assert.Equal(1_206_000_000m, amphenol.SharesOn(new DateOnly(2024, 7, 1)));     // no jump overnight
            Assert.Equal(1_215_000_000m, amphenol.SharesOn(new DateOnly(2026, 9, 2)));
            Assert.Equal(2_430_000_000m, amphenol.SharesOn(new DateOnly(2026, 10, 1)));
            Assert.True(amphenol.IsRestatedFor(splits[0]));     // the count before June 2024 already carries that split
            Assert.False(amphenol.IsRestatedFor(splits[1]));    // the count before September 2026 doesn't carry that one
        }

        [Fact]
        public void TheAuditNamesASplitNotAppliedAndAShareCountThatJumpsWithNoSplit()
        {
            var company = Company([(Q1, 500_000_000m), (Q2, 1_100_000_000m), (Q3, 1_101_000_000m)], new ShareSplit(new DateOnly(2026, 8, 1), 2m, 1.01m));

            var findings = CorporateActionAudit.Audit(company, new DateOnly(2021, 1, 1));

            Assert.Equal(2, findings.Count);
            Assert.Contains("NOT applied", findings[0], StringComparison.Ordinal);
            Assert.Contains("look into it", findings[1], StringComparison.Ordinal);
        }

        private static decimal Factor(IEnumerable<ShareSplit> splits, DateOnly after, DateOnly through) =>
            splits.Where(split => split.Date > after && split.Date <= through).Aggregate(1m, (product, split) => product * split.Ratio);

        /// <summary>The counts as the vendor states them when queried on a day: each in units after every split up to then.</summary>
        private static CompanyFacts Restated(IReadOnlyList<ReportedShares> raw, IReadOnlyList<ShareSplit> splits, DateOnly queried)
        {
            var known = splits.Where(split => split.Date <= queried).ToList();
            var counts = raw.Where(row => row.Date <= queried).Select(row => row with { Shares = row.Shares * Factor(known, row.Date, queried) }).ToList();
            return new CompanyFacts("X", "1", "X", "Common Stock", "US", "NYSE", null, counts, known, counts[^1].Shares / Factor(known.Where(split => !split.IsSimple), counts[^1].Date, queried));
        }

        /// <summary>
        /// Whether some quarter's later splits multiply out to something other than 1 but within 20% of it: a count
        /// restated by that factor or not differs by less than a few quarters' ordinary moves, so no reading of the counts
        /// alone can tell the two apart (the audit flags the jump instead).
        /// </summary>
        private static bool Indistinct(List<ShareSplit> splits) =>
            Enumerable.Range(0, splits.Count)
                .SelectMany(first => Enumerable.Range(1, splits.Count - first).Select(length => splits.Skip(first).Take(length).Aggregate(1m, (product, split) => product * split.Ratio)))
                .Any(product => product != 1m && Math.Abs(Math.Log((double)product)) < Math.Log(1.2));

        /// <summary>
        /// The counts as the vendor sometimes states them: runs of quarters restated for later splits and runs not, as
        /// Honeywell's and DuPont's are.
        /// </summary>
        private static CompanyFacts Mixed(IReadOnlyList<ReportedShares> raw, IReadOnlyList<ShareSplit> splits, Random random)
        {
            var restated = random.Next(2) == 0;
            var counts = raw.Select(row =>
            {
                restated = random.Next(5) == 0 ? !restated : restated;
                return restated ? row with { Shares = row.Shares * Factor(splits, row.Date, DateOnly.MaxValue) } : row;
            }).ToList();
            return new CompanyFacts("X", "1", "X", "Common Stock", "US", "NYSE", null, counts, splits, raw[^1].Shares * Factor(splits.Where(split => split.IsSimple), raw[^1].Date, DateOnly.MaxValue));
        }

        /// <summary>
        /// The counts as the vendor sometimes states them: each restated for the splits up to a day and not after it, the
        /// day changing now and then (Amphenol's March 2024 count carries its June 2024 split, not its September 2026 one).
        /// </summary>
        private static CompanyFacts Through(IReadOnlyList<ReportedShares> raw, IReadOnlyList<ShareSplit> splits, Random random)
        {
            DateOnly Pick() => new DateOnly(2021, 1, 1).AddDays(random.Next(0, 2400));
            var through = Pick();
            var counts = raw.Select(row =>
            {
                through = random.Next(6) == 0 ? Pick() : through;
                return row with { Shares = row.Shares * Factor(splits, row.Date, through) };
            }).ToList();
            return new CompanyFacts("X", "1", "X", "Common Stock", "US", "NYSE", null, counts, splits, raw[^1].Shares * Factor(splits.Where(split => split.IsSimple), raw[^1].Date, DateOnly.MaxValue));
        }

        private static CompanyFacts Company(IEnumerable<(DateOnly Date, decimal Shares)> shares, params ShareSplit[] splits) =>
            new("SNDK", "2023554", "Sandisk Corp", "Common Stock", "US", "NASDAQ", new DateOnly(2025, 2, 24), [.. shares.Select(row => new ReportedShares(row.Date, row.Shares))], splits);
    }
}
