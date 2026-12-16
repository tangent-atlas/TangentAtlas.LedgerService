// <copyright file="QualityRankingTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Threading;
    using System.Threading.Tasks;
    using server::AtlasLedger.Server.Market;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// The quality ranking (TA500Q) on company facts written by hand, the same cases as the forward test's
    /// <c>tests/test_quality.py</c>; the SEC's answers kept and read again; and a past ranking rebuilt from kept answers alone.
    /// </summary>
    public class QualityRankingTests
    {
        private static readonly DateOnly December11 = new(2026, 12, 11);

        [Fact]
        public void GrossProfitToAssetsUsesOnlyWhatWasFiledByTheDay()
        {
            var facts = Read(Facts(
                ("GrossProfit",
                [
                    Fact("2025-12-31", "2026-02-10", 40, "2025-01-01"),
                    Fact("2025-12-31", "2027-02-10", 99, "2025-01-01"),            // restated a year later: not used
                    Fact("2025-09-30", "2025-11-01", 10, "2025-07-01", "10-Q"),    // a quarter: not used
                ]),
                ("Assets", [Fact("2025-12-31", "2026-02-12", 200)])))!;

            Assert.Equal(QualityRules.GrossProfitability, facts.Kind);
            Assert.Equal(new ProfitYear(new DateOnly(2025, 12, 31), new DateOnly(2026, 2, 12), 0.2), facts.Latest(new DateOnly(2026, 3, 13)));
            Assert.Null(facts.Latest(new DateOnly(2026, 2, 11)));     // the assets not yet filed
            Assert.Null(facts.Latest(new DateOnly(2027, 7, 15)));     // more than 550 days old
        }

        [Fact]
        public void APeriodThatIsNotAFullYearIsNotUsed()
        {
            var facts = Read(Facts(
                ("GrossProfit", [Fact("2025-12-31", "2026-02-10", 40, "2025-07-01")]),       // six months, in a 10-K
                ("Assets", [Fact("2025-12-31", "2026-02-10", 200)])));

            Assert.Null(facts);
        }

        [Fact]
        public void RevenueLessCostWhenNoGrossProfitAndReturnOnAssetsWhenNoCost()
        {
            var company = Read(Facts(
                ("Revenues", [Fact("2025-12-31", "2026-02-10", 100, "2025-01-01")]),
                ("CostOfRevenue", [Fact("2025-12-31", "2026-02-11", 70, "2025-01-01")]),
                ("Assets", [Fact("2025-12-31", "2026-02-10", 300)])))!;
            Assert.Equal(QualityRules.GrossProfitability, company.Kind);
            Assert.Equal(0.1, company.Years[0].Value, 12);
            Assert.Equal(new DateOnly(2026, 2, 11), company.Years[0].Known);   // the later of the facts' filings

            var bank = Read(Facts(
                ("Revenues", [Fact("2025-12-31", "2026-02-10", 100, "2025-01-01")]),
                ("NetIncomeLoss", [Fact("2025-12-31", "2026-02-10", 12, "2025-01-01")]),
                ("Assets", [Fact("2025-12-31", "2026-02-10", 1000)])))!;
            Assert.Equal(QualityRules.ReturnOnAssets, bank.Kind);
            Assert.Equal(0.012, bank.Years[0].Value, 12);

            Assert.Null(Read("null"));
            Assert.Null(Read(Facts(("Assets", []))));
        }

        [Fact]
        public void TheFirstTagListedWinsAFiscalYearFiledTheSameDay()
        {
            var facts = Read(Facts(
                ("RevenueFromContractWithCustomerExcludingAssessedTax", [Fact("2025-12-31", "2026-02-10", 500, "2025-01-01")]),
                ("Revenues", [Fact("2025-12-31", "2026-02-10", 100, "2025-01-01")]),
                ("CostOfRevenue", [Fact("2025-12-31", "2026-02-10", 70, "2025-01-01")]),
                ("Assets", [Fact("2025-12-31", "2026-02-10", 300)])))!;

            Assert.Equal(0.1, facts.Years[0].Value, 12);   // Revenues is listed first
        }

        [Fact]
        public void EachGroupIsRankedByItsPercentileAndOnlyTheLargestAreExamined()
        {
            var companies = Enumerable.Range(0, 6).Select(i => Company(i, 1000 - i)).ToList();
            var profitability = new Dictionary<string, Profitability?>
            {
                ["0"] = Year(QualityRules.GrossProfitability, 0.10),
                ["1"] = Year(QualityRules.GrossProfitability, 0.30),
                ["2"] = Year(QualityRules.GrossProfitability, 0.20),
                ["3"] = Year(QualityRules.ReturnOnAssets, 0.02),
                ["4"] = Year(QualityRules.ReturnOnAssets, 0.01),
                ["5"] = Year(QualityRules.GrossProfitability, 0.90),
            };

            var top = QualityRanking.Rank(companies, profitability, December11, universe: 5, size: 3);

            // Gross profitability: C0 1/3, C2 2/3, C1 1; return on assets: C4 1/2, C3 1.  C5, the most profitable, is not
            // among the 5 largest.
            Assert.Equal(["C1", "C3", "C2"], top.Select(row => row.Company.Code));
            Assert.Equal([1, 2, 3], top.Select(row => row.Rank));
            Assert.Equal(QualityRules.ReturnOnAssets, top[1].Kind);
        }

        [Fact]
        public void TiesGoToTheMeasureThenTheLargerCompanyAndACompanyWithNoCikOrNoFactsIsNotRanked()
        {
            var companies = new[] { Company(0, 300), Company(1, 200), Company(2, 100), Company(3, 50) with { Cik = string.Empty } };
            var profitability = new Dictionary<string, Profitability?>
            {
                ["0"] = Year(QualityRules.GrossProfitability, 0.5),
                ["1"] = Year(QualityRules.ReturnOnAssets, 0.5),
                ["2"] = null,
            };

            var top = QualityRanking.Rank(companies, profitability, December11);

            // Both at the top of their groups (percentile 1) with the same measure: the larger first.
            Assert.Equal(["C0", "C1"], top.Select(row => row.Company.Code));
        }

        [Fact]
        public void PercentilesAverageTiedRanksAsPandasDoes()
        {
            Assert.Equal([0.25, 0.625, 0.625, 1.0], QualityRanking.Percentiles([1.0, 2.0, 2.0, 3.0]));
            Assert.Empty(QualityRanking.Percentiles([]));
        }

        [Fact]
        public void AFiscalYearTooOldOrNotYetKnownIsNotUsedButAnEarlierOneIs()
        {
            var facts = new Profitability(
                QualityRules.GrossProfitability,
                [
                    new ProfitYear(new DateOnly(2025, 6, 30), new DateOnly(2025, 8, 10), 0.3),
                    new ProfitYear(new DateOnly(2026, 6, 30), new DateOnly(2027, 2, 1), 0.4),   // filed late
                ]);

            Assert.Equal(0.3, facts.Latest(December11)!.Value);
            Assert.Equal(0.4, facts.Latest(new DateOnly(2027, 2, 1))!.Value);
            Assert.Equal(0.3, facts.Latest(new DateOnly(2025, 6, 30).AddDays(QualityRules.FreshDays))!.Value);
            Assert.Null(facts.Latest(new DateOnly(2025, 6, 30).AddDays(QualityRules.FreshDays + 1)));   // too old, and the next not yet known
            Assert.Null(facts.Latest(new DateOnly(2025, 8, 9)));                                        // nothing known yet
        }

        [Fact]
        public async Task TheSecIsAskedOnceAKeptAnswerAskedAfterTheDayServesAndOfflineNeverAsks()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var sec = new StubSec();
            sec.Answers["/api/xbrl/companyfacts/CIK0000320193.json"] = Facts(
                ("GrossProfit", [Fact("2025-09-27", "2025-10-31", 180, "2024-09-29")]),
                ("Assets", [Fact("2025-09-27", "2025-10-31", 360)]));
            var store = new InMemoryVendorAnswerStore();
            using var client = new HttpClient(sec);
            var source = new SecCompanyFactsSource(client) { Answers = store };

            var first = await source.GetAsync("320193", December11, cancellationToken);
            var again = await source.GetAsync("0000320193", December11, cancellationToken);
            var missing = await source.GetAsync("1", December11, cancellationToken);           // 404: kept as null

            Assert.Equal(0.5, first!.Latest(December11)!.Value);
            Assert.Equal(first.Years, again!.Years);
            Assert.Null(missing);
            Assert.Equal(2, sec.Requests);
            Assert.NotNull(await store.LatestAsync(SecCompanyFactsSource.StoreSource, "companyfacts/CIK0000320193", cancellationToken));

            // Asked on a day before the ranking day: the filings since aren't in it, so the SEC is asked again.
            await source.GetAsync("320193", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1), cancellationToken);
            Assert.Equal(3, sec.Requests);

            var offline = new SecCompanyFactsSource(client) { Answers = store, Offline = true };
            await offline.GetAsync("320193", new DateOnly(2030, 1, 1), cancellationToken);
            await Assert.ThrowsAsync<InvalidOperationException>(() => offline.GetAsync("2", December11, cancellationToken));
            Assert.Equal(3, sec.Requests);
        }

        [Fact]
        public async Task AFolderOfAnswersIsReadAndWrittenInTheForwardTestsFormat()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var folder = Path.Combine(Path.GetTempPath(), $"answers-{Guid.NewGuid():N}");
            try
            {
                var fetchedAt = new DateTime(2026, 12, 12, 1, 30, 26, 333, DateTimeKind.Utc);
                var writer = new FolderVendorAnswerStore(folder, "SEC");
                await writer.SaveAsync("SEC", "companyfacts/CIK0000320193", fetchedAt, "{\"a\":1}"u8.ToArray(), cancellationToken);

                var reader = new FolderVendorAnswerStore(folder, "SEC");
                var kept = await reader.LatestAsync("SEC", "companyfacts/CIK0000320193", cancellationToken);

                Assert.Equal(fetchedAt, kept!.Value.FetchedAt);
                Assert.Equal("{\"a\":1}", Encoding.UTF8.GetString(kept.Value.Body));
                Assert.Null(await reader.LatestAsync("EODHD", "companyfacts/CIK0000320193", cancellationToken));
                Assert.Equal(
                    "companyfacts/CIK0000320193\t2026-12-12T01:30:26.333\t" + FolderVendorAnswerStore.FileName("companyfacts/CIK0000320193"),
                    File.ReadAllText(Path.Combine(folder, FolderVendorAnswerStore.IndexName)).TrimEnd('\n'));
                Assert.Equal(64 + 3, FolderVendorAnswerStore.FileName("x").Length);
            }
            finally
            {
                Directory.Delete(folder, recursive: true);
            }
        }

        [Fact]
        public async Task OfflineTheVendorIsNeverAskedAndNeedsNoToken()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var store = new InMemoryVendorAnswerStore();
            await store.SaveAsync(EodhdRankingSource.StoreSource, "eod-bulk-last-day/US?date=2026-12-11", new DateTime(2026, 12, 12, 1, 0, 0, DateTimeKind.Utc), "[]"u8.ToArray(), cancellationToken);
            var sec = new StubSec();
            using var client = new HttpClient(sec);
            var source = new EodhdRankingSource(client, new MarketHistoryOptions()) { Answers = store, Offline = true };

            Assert.Empty(await source.GetDayAsync(December11, cancellationToken));
            await Assert.ThrowsAsync<InvalidOperationException>(() => source.GetDayAsync(December11.AddDays(-1), cancellationToken));
            Assert.Equal(0, sec.Requests);
        }

        [Fact]
        public void AQualityRankingIsKeptWithEachCompanysMarketValue()
        {
            var ranking = new Ranking(December11, December11, [Company(0, 300), Company(1, 200)], 2, []);
            var quality = QualityRanking.Rank(
                ranking.Companies,
                new Dictionary<string, Profitability?> { ["0"] = Year(QualityRules.GrossProfitability, 0.1), ["1"] = Year(QualityRules.GrossProfitability, 0.2) },
                December11);

            var stored = RankingCommand.ToStored(ranking, quality);

            Assert.Equal([(1, "C1", 200m), (2, "C0", 300m)], stored.Companies.Select(row => (row.Rank, row.Code, row.MarketValue)));
            Assert.Equal("TA500Q", QualityRules.IndexCode);
        }

        private static RankedCompany Company(int i, decimal value) => new(i + 1, $"C{i}", i.ToString(System.Globalization.CultureInfo.InvariantCulture), $"Company {i}", "NYSE", 1m, value, value);

        private static Profitability Year(string kind, double value) => new(kind, [new ProfitYear(new DateOnly(2025, 12, 31), new DateOnly(2026, 2, 1), value)]);

        private static Profitability? Read(string json)
        {
            using var document = JsonDocument.Parse(json);
            return Profitability.Read(document.RootElement);
        }

        private static JsonObject Fact(string end, string filed, double value, string? start = null, string form = "10-K")
        {
            var row = new JsonObject { ["end"] = end, ["filed"] = filed, ["val"] = value, ["form"] = form };
            if (start is not null)
            {
                row["start"] = start;
            }

            return row;
        }

        private static string Facts(params (string Tag, JsonObject[] Rows)[] tags)
        {
            var gaap = new JsonObject();
            foreach (var (tag, rows) in tags)
            {
                gaap[tag] = new JsonObject { ["units"] = new JsonObject { ["USD"] = new JsonArray([.. rows]) } };
            }

            return new JsonObject { ["cik"] = 1, ["facts"] = new JsonObject { ["us-gaap"] = gaap } }.ToJsonString();
        }

        /// <summary>A stand-in for the SEC: an answer by path, 404 for anything else.</summary>
        private sealed class StubSec : HttpMessageHandler
        {
            public Dictionary<string, string> Answers { get; } = new(StringComparer.Ordinal);

            public int Requests { get; private set; }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Requests++;
                return Task.FromResult(this.Answers.TryGetValue(request.RequestUri!.AbsolutePath, out var body)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                    : new HttpResponseMessage(HttpStatusCode.NotFound));
            }
        }
    }
}
