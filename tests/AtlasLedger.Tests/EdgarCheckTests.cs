// <copyright file="EdgarCheckTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.IO;
    using System.Text;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// The cross-check against the SEC's cover counts: reading EDGAR's answer, and comparing it with the shares a ranking
    /// used, by classes, across splits, and with nothing recent.
    /// </summary>
    public class EdgarCheckTests
    {
        /// <summary>EDGAR's answer for a company with three classes, one filing amended, as its API gives it.</summary>
        private const string ThreeClasses = """
            {"cik":1652044,"taxonomy":"dei","tag":"EntityCommonStockSharesOutstanding","units":{"shares":[
              {"end":"2024-04-19","val":5873000000,"accn":"0001652044-24-000053","fy":2024,"fp":"Q1","form":"10-Q","filed":"2024-04-26"},
              {"end":"2024-04-19","val":868000000,"accn":"0001652044-24-000053","fy":2024,"fp":"Q1","form":"10-Q","filed":"2024-04-26"},
              {"end":"2024-04-19","val":5671000000,"accn":"0001652044-24-000053","fy":2024,"fp":"Q1","form":"10-Q","filed":"2024-04-26"},
              {"end":"2024-01-26","val":5899000000,"accn":"0001652044-24-000022","fy":2023,"fp":"FY","form":"10-K","filed":"2024-01-31"},
              {"end":"2024-01-26","val":869000000,"accn":"0001652044-24-000022","fy":2023,"fp":"FY","form":"10-K","filed":"2024-01-31"},
              {"end":"2024-01-26","val":5800000000,"accn":"0001652044-24-000022","fy":2023,"fp":"FY","form":"10-K","filed":"2024-01-31"}
            ]}}
            """;

        [Fact]
        public void EdgarsAnswerIsReadAsOneCountPerFilingWithEachClass()
        {
            var counts = EdgarSharesSource.Parse(new MemoryStream(Encoding.UTF8.GetBytes(ThreeClasses)));
            Assert.Equal(2, counts.Count);
            Assert.Equal(new DateOnly(2024, 1, 26), counts[0].AsOf);
            Assert.Equal("10-K cover", counts[0].Form);
            Assert.Equal(3, counts[1].Classes.Count);
            Assert.Equal(12_412_000_000m, counts[1].Total);
        }

        [Fact]
        public void AnAverageIsKeptOnlyOverAQuarter()
        {
            const string Averages = """
                {"cik":1326801,"units":{"shares":[
                  {"start":"2026-07-01","end":"2026-09-30","val":2552000000,"accn":"0001326801-26-000090","form":"10-Q","filed":"2026-10-30"},
                  {"start":"2026-01-01","end":"2026-09-30","val":2543000000,"accn":"0001326801-26-000090","form":"10-Q","filed":"2026-10-30"}
                ]}}
                """;
            var counts = EdgarSharesSource.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Averages)), "quarter's average", quarterly: true);
            var count = Assert.Single(counts);
            Assert.Equal(2_552_000_000m, count.Total);
            Assert.Equal("10-Q quarter's average", count.Form);
        }

        [Fact]
        public void TheClientNamesUsWithAnEmailAsTheSecAsks()
        {
            using var client = EdgarSharesSource.CreateHttpClient();
            Assert.Equal(EdgarSharesSource.UserAgent, string.Join(' ', client.DefaultRequestHeaders.GetValues("User-Agent")));
            Assert.Contains("@", EdgarSharesSource.UserAgent, StringComparison.Ordinal);
        }

        [Fact]
        public void AnAnswerWithNoSharesIsNoCounts()
        {
            Assert.Empty(EdgarSharesSource.Parse(new MemoryStream(Encoding.UTF8.GetBytes("""{"cik":1,"units":{}}"""))));
        }

        [Fact]
        public void TheLatestCoverCountOnOrBeforeTheDayIsCompared()
        {
            var counts = EdgarSharesSource.Parse(new MemoryStream(Encoding.UTF8.GetBytes(ThreeClasses)));
            var march = EdgarCheck.Compare("GOOGL", new DateOnly(2024, 3, 8), 12_500_000_000m, counts, []);
            Assert.Equal(new DateOnly(2024, 1, 26), march.AsOf);
            Assert.Equal(12_568_000_000m, march.Edgar);
            Assert.True(march.Agrees);

            var june = EdgarCheck.Compare("GOOGL", new DateOnly(2024, 6, 14), 12_412_000_000m, counts, []);
            Assert.Equal(new DateOnly(2024, 4, 19), june.AsOf);
            Assert.Equal(0m, june.Gap);
        }

        [Fact]
        public void OneClassAloneIsAlsoAgreement()
        {
            var counts = EdgarSharesSource.Parse(new MemoryStream(Encoding.UTF8.GetBytes(ThreeClasses)));
            var comparison = EdgarCheck.Compare("GOOGL", new DateOnly(2024, 6, 14), 5_800_000_000m, counts, []);
            Assert.Equal(5_873_000_000m, comparison.Edgar);
            Assert.True(comparison.Agrees);
        }

        [Fact]
        public void BerkshiresClassAIsCountedInClassBShares()
        {
            EdgarCoverCount[] counts = [new(new DateOnly(2024, 4, 22), new DateOnly(2024, 5, 4), "10-Q", [574_000m, 1_314_000_000m])];
            var comparison = EdgarCheck.Compare("BRK-B", new DateOnly(2024, 6, 14), 2_175_000_000m, counts, []);
            Assert.Equal(2_175_000_000m, comparison.Edgar);
            Assert.True(comparison.Agrees);
        }

        [Fact]
        public void ASplitAfterTheCoverCountCarriesItForward()
        {
            EdgarCoverCount[] counts = [new(new DateOnly(2024, 5, 17), new DateOnly(2024, 5, 29), "10-Q", [2_464_000_000m])];
            ShareSplit[] splits = [new(new DateOnly(2024, 6, 10), 10m, 10.1m)];
            var comparison = EdgarCheck.Compare("NVDA", new DateOnly(2024, 6, 14), 24_600_000_000m, counts, splits);
            Assert.Equal(24_640_000_000m, comparison.Edgar);
            Assert.True(comparison.Agrees);
        }

        [Fact]
        public void ACountFiledAfterASplitIsAlreadyInTheNewUnits()
        {
            // Alphabet: its June 30, 2022 balance-sheet count filed July 27, after its 20-for-1 of July 15, in new shares.
            EdgarCoverCount[] counts = [new(new DateOnly(2022, 6, 30), new DateOnly(2022, 7, 27), "10-Q balance sheet", [13_100_000_000m])];
            ShareSplit[] splits = [new(new DateOnly(2022, 7, 15), 20m, 19.9m)];
            var comparison = EdgarCheck.Compare("GOOGL", new DateOnly(2022, 9, 9), 13_100_000_000m, counts, splits);
            Assert.Equal(13_100_000_000m, comparison.Edgar);
            Assert.True(comparison.Agrees);
        }

        [Fact]
        public void ACountStatedAgainInALaterFilingIsNotUsedBeforeThatFiling()
        {
            // A December count stated in the 10-K before a 3-for-1 split, and again a year later in new shares.
            EdgarCoverCount[] counts =
            [
                new(new DateOnly(2020, 12, 31), new DateOnly(2021, 2, 23), "10-K balance sheet", [88_000_000m]),
                new(new DateOnly(2020, 12, 31), new DateOnly(2022, 2, 22), "10-K balance sheet", [264_000_000m]),
            ];
            ShareSplit[] splits = [new(new DateOnly(2021, 4, 1), 3m, 2.98m)];
            var march = EdgarCheck.Compare("SHW", new DateOnly(2021, 3, 12), 88_500_000m, counts, splits);
            Assert.Equal(88_000_000m, march.Edgar);
            Assert.True(march.Agrees);

            var june = EdgarCheck.Compare("SHW", new DateOnly(2021, 6, 11), 265_000_000m, counts, splits);
            Assert.Equal(264_000_000m, june.Edgar);   // the 10-K of February 2021, carried over the April split
            Assert.True(june.Agrees);
        }

        [Fact]
        public void ASpinOffRecordedAsASplitDoesNotCarryItForward()
        {
            EdgarCoverCount[] counts = [new(new DateOnly(2024, 3, 1), new DateOnly(2024, 4, 25), "10-Q", [1_088_000_000m])];
            ShareSplit[] splits = [new(new DateOnly(2024, 4, 2), 1.253m, 1.25m)];
            var comparison = EdgarCheck.Compare("GE", new DateOnly(2024, 6, 14), 1_088_000_000m, counts, splits);
            Assert.Equal(0m, comparison.Gap);
        }

        [Fact]
        public void AGapOfMoreThanFivePercentIsNamed()
        {
            EdgarCoverCount[] counts = [new(new DateOnly(2025, 4, 18), new DateOnly(2025, 4, 25), "10-Q", [650_000_000m])];
            var comparison = EdgarCheck.Compare("HON", new DateOnly(2025, 6, 13), 325_000_000m, counts, []);
            Assert.Equal(-0.5m, comparison.Gap);
            Assert.False(comparison.Agrees);
        }

        [Fact]
        public void NothingRecentIsNoComparison()
        {
            EdgarCoverCount[] counts = [new(new DateOnly(2023, 1, 20), new DateOnly(2023, 2, 1), "10-K", [1_000_000m])];
            var comparison = EdgarCheck.Compare("X", new DateOnly(2024, 6, 14), 1_000_000m, counts, []);
            Assert.Null(comparison.Edgar);
            Assert.Null(comparison.Gap);
            Assert.False(comparison.Agrees);
        }
    }
}
