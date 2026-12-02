// <copyright file="RankingRulesTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Linq;
    using System.Text.Json;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// The ranking's rules, as the forward test applies them (forward/rules.py, forward/eodhd.py): the quarter's days,
    /// twelve months of trading, Berkshire's units, who is eligible, and share classes as one company.
    /// </summary>
    public class RankingRulesTests
    {
        [Fact]
        public void TheRankingIsTheSecondFridayAndTheRebalanceTheThird()
        {
            Assert.Equal((new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18)), RankingRules.QuarterDates(2026, 12));
            Assert.Equal((new DateOnly(2026, 9, 11), new DateOnly(2026, 9, 18)), RankingRules.QuarterDates(2026, 9));
            Assert.Equal((new DateOnly(2021, 3, 12), new DateOnly(2021, 3, 19)), RankingRules.QuarterDates(2021, 3));   // March 1, 2021 was a Monday
            Assert.Equal(
                [new DateOnly(2026, 3, 13), new DateOnly(2026, 6, 12), new DateOnly(2026, 9, 11), new DateOnly(2026, 12, 11)],
                RankingRules.RankingDays(new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)));
            Assert.Equal(new DateOnly(2026, 9, 11), RankingRules.LatestRankingDay(new DateOnly(2026, 12, 1)));
            Assert.Equal(new DateOnly(2026, 12, 11), RankingRules.LatestRankingDay(new DateOnly(2026, 12, 11)));
        }

        [Fact]
        public void AListingIsSeasonedAfterTwelveMonthsAndTheLastDayOfAShorterMonthCounts()
        {
            Assert.Equal(new DateOnly(2025, 12, 11), RankingRules.SeasoningDate(new DateOnly(2026, 12, 11)));
            Assert.Equal(new DateOnly(2023, 2, 28), RankingRules.SeasoningDate(new DateOnly(2024, 2, 29)));
            Assert.Equal(new DateOnly(2025, 9, 30), RankingRules.SeasoningDate(new DateOnly(2026, 9, 30)));
        }

        [Fact]
        public void BerkshiresSharesAreInTheUnitsOfEachClassesPrice()
        {
            Assert.Equal(2_160_000_000m, RankingRules.InClassUnits("BRK-B", 1_440_000m));     // reported in Class A equivalents
            Assert.Equal(2_160_000_000m, RankingRules.InClassUnits("BRK-B", 2_160_000_000m));
            Assert.Equal(1_440_000m, RankingRules.InClassUnits("BRK-A", 2_160_000_000m));
            Assert.Equal(15_000_000_000m, RankingRules.InClassUnits("AAPL", 15_000_000_000m));
        }

        [Theory]
        [InlineData("AAPL", "Apple Inc", "Common Stock", "US", "NASDAQ", true, true)]
        [InlineData("AAPL", "Apple Inc", "Common Stock", "", "NASDAQ", true, true)] // no address: kept
        [InlineData("TSM", "Taiwan Semiconductor", "Common Stock", "Taiwan", "NYSE", true, false)] // head office abroad
        [InlineData("TSM", "Taiwan Semiconductor", "Depositary Receipt", "US", "NYSE", true, false)] // the ADR flag
        [InlineData("SPCX", "SpaceX", "Common Stock", "US", "NASDAQ", false, false)] // not twelve months yet
        [InlineData("ET", "Energy Transfer LP", "Common Stock", "US", "NYSE", true, false)] // a partnership
        [InlineData("XYZ", "Something ADR", "Common Stock", "US", "NYSE", true, false)]
        [InlineData("SPY", "SPDR S&P 500", "ETF", "US", "NYSE ARCA", true, false)]
        [InlineData("OTCX", "Over The Counter Co", "Common Stock", "US", "OTC", true, false)] // NYSE and Nasdaq only
        public void OnlyUsCommonStockOnTheNyseOrNasdaqTradedTwelveMonthsIsRanked(string code, string name, string type, string country, string exchange, bool seasoned, bool eligible)
        {
            var candidate = new RankingCandidate(code, "1", name, type, country, exchange, 100m, 1_000m, 1_000_000m, seasoned);
            Assert.Equal(eligible, RankingRules.IsEligible(candidate));
        }

        [Fact]
        public void ShareClassesAreOneCompanyValuedAtItsLargestClassAndHeldThroughItsMostTraded()
        {
            RankingCandidate[] candidates =
            [
                new("GOOGL", "1652044", "Alphabet Inc Class A", "Common Stock", "US", "NASDAQ", 300m, 30_000_000m, 5_800_000_000m, true),
                new("GOOG", "1652044", "Alphabet Inc Class C", "Common Stock", "US", "NASDAQ", 301m, 20_000_000m, 5_500_000_000m, true),
                new("MSFT", "789019", "Microsoft Corporation", "Common Stock", "US", "NASDAQ", 400m, 20_000_000m, 7_400_000_000m, true),
                new("TSM", "1046179", "Taiwan Semiconductor", "Depositary Receipt", "Taiwan", "NYSE", 300m, 10_000_000m, 26_000_000_000m, true),
            ];

            var ranked = RankingRules.Rank(candidates, 10);

            Assert.Equal(["MSFT", "GOOGL"], ranked.Select(company => company.Code));
            Assert.Equal(300m * 5_800_000_000m, ranked[1].Value);   // the largest class's shares × price
            Assert.Equal([1, 2], ranked.Select(company => company.Rank));
            Assert.Single(RankingRules.Rank(candidates, 1));
        }

        [Fact]
        public void BerkshireIsHeldThroughTheClassWithTheMostSharesTradedNeverTheDearOne()
        {
            // September 2022 to June 2024 the ranking held BRK-A: more dollars traded some days, at about $700,000 a share.
            RankingCandidate[] candidates =
            [
                new("BRK-A", "1067983", "Berkshire Hathaway Inc", "Common Stock", "US", "NYSE", 700_000m, 9_000m, 1_440_000m, true),
                new("BRK-B", "1067983", "Berkshire Hathaway Inc", "Common Stock", "US", "NYSE", 466m, 4_000_000m, 2_160_000_000m, true),
            ];

            var ranked = RankingRules.Rank(candidates, 10);

            Assert.True(candidates[0].DollarVolume > candidates[1].DollarVolume);
            Assert.Equal("BRK-B", Assert.Single(ranked).Code);
        }

        [Fact]
        public void AHeadOfficeIsCorrectedForTheDaysBeforeItMoved()
        {
            Assert.Equal("Canada", RankingCorrections.CountryOn("BAM", "United States", new DateOnly(2024, 9, 13)));
            Assert.Equal("United States", RankingCorrections.CountryOn("BAM", "United States", new DateOnly(2025, 3, 18)));
            Assert.Equal("United States", RankingCorrections.CountryOn("MSFT", "United States", new DateOnly(2021, 3, 12)));
            Assert.All(RankingCorrections.Countries, correction => Assert.False(string.IsNullOrWhiteSpace(correction.Source)));
        }

        [Fact]
        public void SharesAreAsTheyStoodOnTheDayNotRestatedForLaterSplits()
        {
            // Sandisk (EODHD support, December 1, 2026): an 8-for-1 split on November 20, 2026; the vendor restates every
            // past count for it (148.1 million in April reads 1.18 billion) but not the closes ($1,633.35 on September 11).
            using var splits = JsonDocument.Parse("""[ { "date": "2026-11-20", "split": "8.000000/1.000000" } ]""");
            var facts = new CompanyFacts("SNDK", "2023554", "Sandisk Corp", "Common Stock", "US", "NASDAQ", new DateOnly(2025, 2, 24), [new(new DateOnly(2026, 6, 30), 1_240_000_000m)], EodhdRankingSource.ParseSplits(splits.RootElement));

            Assert.Equal(155_000_000m, facts.SharesOn(new DateOnly(2026, 9, 11)));     // before the split: in that day's units
            Assert.Equal(1_240_000_000m, facts.SharesOn(new DateOnly(2026, 11, 20)));  // the split's own day: its close is split already
            Assert.Equal(1_240_000_000m, facts.SharesOn(new DateOnly(2026, 12, 11)));
            Assert.Single(facts.Splits);
        }

        [Fact]
        public void TheVendorsCompanyDataIsReadAsTheForwardTestReadsIt()
        {
            using var general = JsonDocument.Parse("""{ "Name": "Taiwan Semiconductor", "Type": "Common Stock", "HomeCategory": "ADR", "Exchange": "NYSE", "CIK": "0001046179", "CountryISO": "US", "AddressData": { "Country": "Taiwan" } }""");
            using var shares = JsonDocument.Parse("""{ "annual": {}, "quarterly": { "0": { "dateFormatted": "2026-09-30", "shares": 5186000000 }, "1": { "dateFormatted": "2026-06-30", "shares": "5180000000" }, "2": { "dateFormatted": "NA", "shares": 1 } } }""");

            var facts = EodhdRankingSource.ParseCompany("TSM", general.RootElement, shares.RootElement, new DateOnly(1997, 10, 9), []);

            Assert.Equal(("1046179", "Depositary Receipt", "Taiwan", "NYSE"), (facts.Cik, facts.SecurityType, facts.Country, facts.Exchange));
            Assert.Equal(5_180_000_000m, facts.SharesOn(new DateOnly(2026, 9, 11)));   // the September quarter hasn't ended
            Assert.Equal(5_186_000_000m, facts.SharesOn(new DateOnly(2026, 12, 11)));
            Assert.Equal(0m, facts.SharesOn(new DateOnly(2026, 6, 1)));

            using var american = JsonDocument.Parse("""{ "Name": "Apple Inc", "Type": "Common Stock", "AddressData": { "Country": "United States" } }""");
            Assert.Equal("US", EodhdRankingSource.HeadOffice(american.RootElement));
            Assert.Equal(string.Empty, EodhdRankingSource.HeadOffice(JsonElement.Parse("""{ "AddressData": "NA" }""")));
        }
    }
}
