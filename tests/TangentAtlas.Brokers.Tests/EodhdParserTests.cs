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

        [Theory]
        [InlineData("773.915", "773.92")] // MU, December 22: the exchange printed whole cents
        [InlineData("728.6961", "728.70")]
        [InlineData("0.12345", "0.1235")] // below a dollar exchanges trade in hundredths of a cent
        [InlineData("0.99999", "1.00")]
        public void PricesAreOnTheExchangesStep(string published, string step)
        {
            var traded = decimal.Parse(step, System.Globalization.CultureInfo.InvariantCulture);
            Assert.Equal(traded, EodhdParser.ParseBulkCloses($$"""[{"code":"AAA","date":"2026-12-22","close":{{published}}}]""").Single().Close);
            Assert.Equal(traded, EodhdParser.ParseDelayed($$"""[{"code":"AAA.US","timestamp":1765206000,"close":{{published}}}]""").Prices.Single().Value);
        }

        [Fact]
        public void APriceTooSmallToTradeIsNoPrice() =>
            Assert.Empty(EodhdParser.ParseBulkCloses("""[{"code":"AAA","date":"2026-12-22","close":0.00001}]"""));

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
