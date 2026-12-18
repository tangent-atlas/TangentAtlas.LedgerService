// <copyright file="Section20Tests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using AtlasLedger.Model;
    using Xunit;

    /// <summary>
    /// Pre-registration §20 in one place: the shared library's portfolio against the forward test's own whole-share portfolio
    /// (<c>forward/holdings.py</c>, the arithmetic the Joe 20 by Size at 18% and the backtests run).  <c>Data/section20-parity.csv</c>
    /// is that code's path on synthetic prices: an account of $1,000,000 over 400 days of four listings with a stormy
    /// stretch, quarterly dividends on two of them and a 3-for-1 split, started at day 30 seeded with the weights' last 21
    /// returns, a rebalance at day 250 that drops BBB and adds DDD.  Made by running the forward test; no vendor prices.
    /// </summary>
    public sealed class Section20Tests
    {
        [Fact]
        public void TheSharedPortfolioFollowsTheForwardTestsToTheCent()
        {
            var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Data", "section20-parity.csv"));
            var header = lines[0].Split(',');
            var codes = header[1..5];
            var rows = lines.Skip(1).Select(line => line.Split(',')).ToArray();
            double Cell(int day, string column) => double.Parse(rows[day][Array.IndexOf(header, column)], CultureInfo.InvariantCulture);
            Dictionary<string, double> ClosesOn(int day) => codes.ToDictionary(code => code, code => Cell(day, code), StringComparer.Ordinal);
            var weights = new Dictionary<string, double> { ["AAA"] = 0.4, ["BBB"] = 0.35, ["CCC"] = 0.25 };
            var portfolio = new ThermostatPortfolio(weights, 0.15m, 1_000_000d);
            Dictionary<string, double> Actions(int day, string kind, double none) =>
                portfolio.Shares.Keys.Where(code => Cell(day, code + kind) != none).ToDictionary(code => code, code => Cell(day, code + kind), StringComparer.Ordinal);
            double Return(string code, int day) => (((Cell(day, code) * Cell(day, code + "_split")) + Cell(day, code + "_dividend")) / Cell(day - 1, code)) - 1;

            const int Start = 30;
            portfolio.Seed(Enumerable.Range(Start - Thermostat.DefaultWindow + 1, Thermostat.DefaultWindow).Select(day => weights.Sum(pair => pair.Value * Return(pair.Key, day))));
            Assert.True(portfolio.Start(ClosesOn(Start)));
            Check(Start);
            var tradedAll = 0;
            for (var day = Start + 1; day < rows.Length; day++)
            {
                Assert.True(portfolio.Close(ClosesOn(day), 0d, Actions(day, "_dividend", 0d), Actions(day, "_split", 1d)));
                tradedAll += Math.Abs(portfolio.Measured!.Value - portfolio.StockShare(ClosesOn(day))) < 0.001 ? 1 : 0;
                if (day == 250)
                {
                    portfolio.Rebalance(new Dictionary<string, double> { ["AAA"] = 300, ["CCC"] = 200, ["DDD"] = 500 }, ClosesOn(day));
                }

                Check(day);
            }

            // The path crossed the band (each crossing leaves the share at the measure, to a whole share) and held inside it.
            Assert.InRange(tradedAll, 5, 300);
            Assert.DoesNotContain("BBB", portfolio.Shares.Keys);

            void Check(int day)
            {
                Assert.Equal(Cell(day, "value"), portfolio.Value(ClosesOn(day)), 1e-6);
                Assert.Equal(Cell(day, "cash"), portfolio.Reserve, 1e-6);
            }
        }

        [Fact]
        public void PastTheBandEveryHoldingTradesAndInsideItTheShareIsLeftWhereItDrifted()
        {
            Assert.Equal((0.60m, true), Thermostat.Settle(0.60m, 0.57m));
            Assert.Equal((0.58m, false), Thermostat.Settle(0.60m, 0.58m));
            Assert.Equal((0.62m, false), Thermostat.Settle(0.60m, 0.62m));
            Assert.Equal((1m, true), Thermostat.Settle(1m, 0.97m));
            Assert.Equal((0.99m, false), Thermostat.Settle(1m, 0.99m));
        }
    }
}
