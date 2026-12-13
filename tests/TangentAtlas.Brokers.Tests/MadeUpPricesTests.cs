// <copyright file="MadeUpPricesTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using TangentAtlas.PlayMoney.Service.Market;
    using Xunit;

    /// <summary>
    /// Made-up prices trade like a real exchange's (founder, December 11): each security at its own random moments, as often
    /// as its volume says, and a day's moves about its daily volatility however often it trades.
    /// </summary>
    public sealed class MadeUpPricesTests
    {
        private static readonly TimeSpan Day = TimeSpan.FromHours(7);

        private static readonly DateTimeOffset Open = new(2026, 12, 11, 14, 0, 0, TimeSpan.Zero);

        [Fact]
        public void ADayOfTradesMovesAboutTheDailyVolatilityHoweverOftenItTrades()
        {
            foreach (var perSecond in new[] { 0.05, 2.0 })
            {
                var prices = new MadeUpPrices(new Random(7), Day, 0.015);
                prices.SetTradeRates(new Dictionary<string, double> { ["AAA"] = perSecond });
                var endOfDay = new List<double>();
                for (var run = 0; run < 300; run++)
                {
                    var opened = Open.AddDays(run);
                    var last = 100m;
                    for (var now = opened; now <= opened + Day; now += TimeSpan.FromSeconds(1))
                    {
                        last = prices.Advance([new("AAA", last)], now, opened).SingleOrDefault().Value is var moved && moved != 0m ? moved : last;
                    }

                    endOfDay.Add(Math.Log((double)last / 100.0));
                }

                var mean = endOfDay.Average();
                var deviation = Math.Sqrt(endOfDay.Sum(r => (r - mean) * (r - mean)) / (endOfDay.Count - 1));
                Assert.InRange(deviation, 0.011, 0.019);
            }
        }

        [Fact]
        public void EachSecurityTradesAtItsOwnRandomMomentsAsOftenAsItsRate()
        {
            var prices = new MadeUpPrices(new Random(3), Day, 0.02);
            prices.SetTradeRates(new Dictionary<string, double> { ["BUSY"] = 4.0, ["QUIET"] = 0.02 });
            var moves = new Dictionary<string, int> { ["BUSY"] = 0, ["QUIET"] = 0 };
            var lasts = new Dictionary<string, decimal> { ["BUSY"] = 250m, ["QUIET"] = 250m };
            var together = 0;
            for (var now = Open; now < Open.AddMinutes(10); now += TimeSpan.FromMilliseconds(100))
            {
                var moved = prices.Advance(lasts, now, Open);
                together += moved.Count == 2 ? 1 : 0;
                foreach (var (securityId, price) in moved)
                {
                    moves[securityId]++;
                    lasts[securityId] = price;
                }
            }

            // Ten minutes: the busy one changes price most of its 2,400 trades (some land on the same cent); the quiet one a dozen or so.
            Assert.InRange(moves["BUSY"], 1_200, 2_600);
            Assert.InRange(moves["QUIET"], 3, 30);
            Assert.True(together < 30);   // they don't move in step
        }

        [Fact]
        public void TheTradeRateIsTheDollarVolumeSpreadOverTheDayAtMostAScreensUpdates()
        {
            var rates = MadeUpPrices.TradeRates(
                new Dictionary<string, double> { ["MEGA"] = 10e9, ["SMALL"] = 2.34e6, ["NONE"] = 0 },
                10_000,
                TimeSpan.FromHours(6.5),
                4);

            Assert.Equal(4.0, rates["MEGA"]);
            Assert.Equal(0.01, rates["SMALL"], 6);   // 234 trades a day: one every 100 seconds
            Assert.False(rates.ContainsKey("NONE"));
        }

        [Fact]
        public void PricesAreToTheCentAndNeverBelowIt()
        {
            var prices = new MadeUpPrices(new Random(1), Day, 2.0, defaultTradesPerSecond: 5);
            var lasts = new Dictionary<string, decimal> { ["AAA"] = 0.02m, ["BBB"] = 33.333m };
            for (var now = Open; now < Open.AddMinutes(5); now += TimeSpan.FromMilliseconds(250))
            {
                foreach (var (securityId, price) in prices.Advance(lasts, now, Open))
                {
                    Assert.True(price >= 0.01m && price == Math.Round(price, 2));
                    lasts[securityId] = price;
                }
            }
        }

        [Fact]
        public void TheDaysFirstTradeIsSizedFromTheOpenNotFromYesterday()
        {
            var prices = new MadeUpPrices(new Random(5), Day, 0.015, defaultTradesPerSecond: 1);
            var last = 100m;
            for (var now = Open; now < Open.AddMinutes(1); now += TimeSpan.FromMilliseconds(100))
            {
                last = prices.Advance([new("AAA", last)], now, Open).SingleOrDefault().Value is var moved && moved != 0m ? moved : last;
            }

            // The next morning, a minute in: a minute's move, not a night's and a day's.
            var tomorrow = Open.AddDays(1);
            var first = prices.Advance([new("AAA", last)], tomorrow.AddMinutes(1), tomorrow).SingleOrDefault().Value;
            Assert.True(first == 0m || Math.Abs((double)(first / last) - 1) < 0.01);
        }
    }
}
