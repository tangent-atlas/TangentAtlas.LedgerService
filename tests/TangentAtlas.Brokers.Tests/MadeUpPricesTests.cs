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

    /// <summary>Made-up prices look like the security's own: a day's moves are about its daily volatility.</summary>
    public sealed class MadeUpPricesTests
    {
        [Fact]
        public void ADayOfStepsMovesAboutTheDailyVolatility()
        {
            var tick = TimeSpan.FromSeconds(15);
            var day = TimeSpan.FromHours(7);
            var prices = new MadeUpPrices(new Random(7), day, 0.015);
            var endOfDay = new List<double>();
            for (var run = 0; run < 400; run++)
            {
                IReadOnlyList<KeyValuePair<string, decimal>> lasts = [new("AAA", 100m)];
                for (var step = 0; step < day / tick; step++)
                {
                    lasts = prices.Step(lasts, tick);
                }

                endOfDay.Add(Math.Log((double)lasts[0].Value / 100.0));
            }

            var mean = endOfDay.Average();
            var deviation = Math.Sqrt(endOfDay.Sum(r => (r - mean) * (r - mean)) / (endOfDay.Count - 1));
            Assert.InRange(deviation, 0.012, 0.018);
        }

        [Fact]
        public void PricesAreToTheCentAndNeverBelowIt()
        {
            var prices = new MadeUpPrices(new Random(1), TimeSpan.FromHours(7), 2.0);
            IReadOnlyList<KeyValuePair<string, decimal>> lasts = [new("AAA", 0.02m), new("BBB", 33.333m)];
            for (var step = 0; step < 200; step++)
            {
                lasts = prices.Step(lasts, TimeSpan.FromMinutes(5));
                Assert.All(lasts, p => Assert.True(p.Value >= 0.01m && p.Value == Math.Round(p.Value, 2)));
            }
        }
    }
}
