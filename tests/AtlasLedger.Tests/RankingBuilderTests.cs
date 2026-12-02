// <copyright file="RankingBuilderTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using server::AtlasLedger.Server.Ranking;
    using Xunit;

    /// <summary>
    /// A ranking from the vendor's data: the whole market's file for the day (a holiday falls back to the day before), the
    /// pool by value traded, funds and other exchanges skipped before any company data is asked for, delisted companies
    /// ranked as they were, and company data asked once across days.
    /// </summary>
    public class RankingBuilderTests
    {
        private static readonly DateOnly Friday = new(2022, 6, 10);

        [Fact]
        public async Task ARankingUsesThatDaysCloseAndTheSharesReportedByThenWithNoSurvivors()
        {
            var source = new FakeSource();
            source.Days[Friday] =
            [
                new("AAPL", 140m, 90_000_000m),
                new("FB", 175m, 25_000_000m),          // since renamed: ranked under the code it had
                new("TWTR", 40m, 20_000_000m),         // since delisted: ranked as it was
                new("SPY", 390m, 100_000_000m),        // a fund: skipped
                new("NEWCO", 50m, 50_000_000m),        // listed six months earlier: not seasoned
            ];
            source.Company("AAPL", "320193", firstClose: new DateOnly(1980, 12, 12), (new DateOnly(2022, 3, 26), 16_200_000_000m), (new DateOnly(2022, 6, 25), 16_000_000_000m));
            source.Company("FB", "1326801", firstClose: new DateOnly(2012, 5, 18), (new DateOnly(2022, 3, 31), 2_700_000_000m));
            source.Company("TWTR", "1418091", firstClose: new DateOnly(2013, 11, 7), (new DateOnly(2022, 3, 31), 765_000_000m));
            source.Company("NEWCO", "9", firstClose: new DateOnly(2022, 1, 3), (new DateOnly(2022, 3, 31), 9_000_000_000m));
            source.Symbols["SPY"] = new VendorSymbol("SPY", "ETF", "NYSE ARCA", false);
            source.Symbols["TWTR"] = new VendorSymbol("TWTR", "Common Stock", "NYSE", true);

            var ranking = await new RankingBuilder(source).BuildAsync(Friday, CancellationToken.None);

            Assert.Equal(["AAPL", "FB", "TWTR"], ranking.Companies.Select(company => company.Code));
            Assert.Equal(140m * 16_200_000_000m, ranking.Companies[0].Value);   // the June quarter hadn't ended
            Assert.DoesNotContain("SPY", source.Asked);
            Assert.Equal(4, ranking.Examined);
        }

        [Fact]
        public async Task AHolidayRanksAtTheLastCloseBeforeItAndCompanyDataIsAskedOnce()
        {
            var source = new FakeSource();
            var goodFriday = new DateOnly(2023, 4, 7);
            source.Days[goodFriday.AddDays(-1)] = [new("MSFT", 290m, 30_000_000m)];
            source.Days[goodFriday.AddDays(6)] = [new("MSFT", 285m, 30_000_000m)];
            source.Company("MSFT", "789019", firstClose: new DateOnly(1986, 3, 13), (new DateOnly(2022, 12, 31), 7_440_000_000m));
            var builder = new RankingBuilder(source);

            var first = await builder.BuildAsync(goodFriday, CancellationToken.None);
            var second = await builder.BuildAsync(goodFriday.AddDays(6), CancellationToken.None);

            Assert.Equal(goodFriday.AddDays(-1), first.TradingDay);
            Assert.Equal(goodFriday.AddDays(6), second.TradingDay);
            Assert.Equal(1, source.Asked.Count(code => code == "MSFT"));
        }

        [Fact]
        public async Task AListingTheVendorKnowsNothingAboutIsNamed()
        {
            var source = new FakeSource();
            source.Days[Friday] = [new("GHOST", 10m, 1_000_000m)];

            var ranking = await new RankingBuilder(source).BuildAsync(Friday, CancellationToken.None);

            Assert.Empty(ranking.Companies);
            Assert.Equal(["GHOST"], ranking.Unknown);
        }

        private sealed class FakeSource : IRankingSource
        {
            private readonly Dictionary<string, CompanyFacts> companies = new(StringComparer.Ordinal);

            public Dictionary<DateOnly, IReadOnlyList<DailyBar>> Days { get; } = [];

            public Dictionary<string, VendorSymbol> Symbols { get; } = new(StringComparer.Ordinal);

            public List<string> Asked { get; } = [];

            public void Company(string code, string cik, DateOnly firstClose, params (DateOnly Date, decimal Shares)[] shares) =>
                this.companies[code] = new CompanyFacts(code, cik, code + " Inc", "Common Stock", "US", "NASDAQ", firstClose, [.. shares.Select(row => new ReportedShares(row.Date, row.Shares))], []);

            public Task<IReadOnlyList<DailyBar>> GetDayAsync(DateOnly day, CancellationToken cancellationToken) =>
                Task.FromResult(this.Days.GetValueOrDefault(day) ?? []);

            public Task<IReadOnlyDictionary<string, VendorSymbol>> GetSymbolsAsync(CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyDictionary<string, VendorSymbol>>(this.Symbols);

            public Task<IReadOnlyList<RawClose>> GetClosesAsync(string code, DateOnly first, DateOnly last, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<RawClose>>([]);

            public Task<CompanyFacts?> GetCompanyAsync(string code, CancellationToken cancellationToken)
            {
                lock (this.Asked)
                {
                    this.Asked.Add(code);
                }

                return Task.FromResult(this.companies.GetValueOrDefault(code));
            }
        }
    }
}
