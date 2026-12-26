// <copyright file="EodhdParserTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Linq;
    using TangentAtlas.PlayMoney.Service.Market;
    using Xunit;

    /// <summary>EODHD's answers are read as they come, from made-up answers of the same shape.</summary>
    public sealed class EodhdParserTests
    {
        [Fact]
        public void ListingsKeepStockAndFundsOnly()
        {
            const string Json = """
                [{"Code":"AAA","Name":"Alpha","Country":"USA","Exchange":"NYSE","Currency":"USD","Type":"Common Stock"},
                 {"Code":"FFF","Name":"Fund","Exchange":"NYSE ARCA","Currency":"USD","Type":"ETF"},
                 {"Code":"PPP","Name":"Preferred","Exchange":"NYSE","Currency":"USD","Type":"Preferred Stock"}]
                """;

            var listings = EodhdParser.ParseListings(Json);

            Assert.Equal(["AAA", "FFF"], listings.Select(l => l.Code));
            Assert.True(listings[1].IsFund);
        }

        [Fact]
        public void ClosesReadNumbersOrText()
        {
            const string Json = """
                [{"code":"AAA","exchange_short_name":"US","date":"2026-12-07","close":120.5,"volume":1520300},
                 {"code":"BBB","date":"2026-12-07","close":"55.25"},
                 {"code":"CCC","date":"2026-12-07","close":"NA"}]
                """;

            var closes = EodhdParser.ParseBulkCloses(Json);

            Assert.Equal([("AAA", 120.5m, (long?)1_520_300), ("BBB", 55.25m, null)], closes.Select(c => (c.Code, c.Close, c.Volume)));
            Assert.All(closes, c => Assert.Equal(new DateOnly(2026, 12, 7), c.Day));
        }

        [Fact]
        public void AClosesPriceIsOneAnExchangePrints()
        {
            // Founder, December 26: orders fill at the close as a real broker's do, in whole cents (hundredths of one under a dollar).
            const string Json = """
                [{"code":"AAA","date":"2026-12-07","close":73.915},
                 {"code":"BBB","date":"2026-12-07","close":49.8101},
                 {"code":"CCC","date":"2026-12-07","close":0.51235},
                 {"code":"DDD","date":"2026-12-07","close":0.00004}]
                """;

            Assert.Equal([("AAA", 73.92m), ("BBB", 49.81m), ("CCC", 0.5124m)], EodhdParser.ParseBulkCloses(Json).Select(c => (c.Code, c.Close)));
        }

        [Fact]
        public void ADelayedPriceIsOneAnExchangePrints() =>
            Assert.Equal(73.92m, EodhdParser.ParseDelayed("""[{"code":"AAA.US","timestamp":1765206000,"close":73.915}]""").Prices.Single().Value);

        [Fact]
        public void SplitsAreNewSharesForEachOld()
        {
            const string Json = """[{"code":"AAA","exchange":"US","date":"2026-12-08","split":"3.000000/2.000000"}]""";

            Assert.Equal(1.5m, EodhdParser.ParseBulkSplits(Json).Single().Value);
        }

        [Fact]
        public void DelayedPricesAreFromTheLatestTimeAnyOfThemCarries()
        {
            // BRK-B last traded a minute before AAA: at 1765206000 it still stands at that price.
            const string Json = """
                [{"code":"AAA.US","timestamp":1765206000,"gmtoffset":0,"open":100,"close":101.25,"previousClose":100},
                 {"code":"BRK-B.US","timestamp":1765205940,"close":"55.5"},
                 {"code":"CCC.US","timestamp":"NA","close":"NA"}]
                """;

            var delayed = EodhdParser.ParseDelayed(Json);

            Assert.Equal([("AAA", 101.25m), ("BRK-B", 55.5m)], delayed.Prices.Select(p => (p.Key, p.Value)));
            Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1765206000), delayed.AsOf);
            Assert.Null(EodhdParser.ParseDelayed("[]").AsOf);
        }
    }
}
