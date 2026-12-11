// <copyright file="MadeUpPrices.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Made-up prices: each tick, each price takes a random step sized to its security's daily volatility, so a day's made-up
    /// moves look like that security's real ones.  They are for show only and are labelled simulated.
    /// </summary>
    /// <param name="random">The random numbers.</param>
    /// <param name="dayLength">The length of the simulated day.</param>
    /// <param name="defaultDailyVolatility">The daily volatility of a security without enough history.</param>
    public sealed class MadeUpPrices(Random random, TimeSpan dayLength, double defaultDailyVolatility)
    {
        private IReadOnlyDictionary<string, double> volatilities = new Dictionary<string, double>();

        /// <summary>Sets each security's daily volatility (once a day).</summary>
        /// <param name="daily">The volatilities, by security.</param>
        public void SetVolatilities(IReadOnlyDictionary<string, double> daily) => this.volatilities = daily ?? throw new ArgumentNullException(nameof(daily));

        /// <summary>Takes one step from each price.</summary>
        /// <param name="lasts">The last prices.</param>
        /// <param name="tick">The time since the last step.</param>
        /// <returns>The new prices, to the cent, never below a cent.</returns>
        public IReadOnlyList<KeyValuePair<string, decimal>> Step(IEnumerable<KeyValuePair<string, decimal>> lasts, TimeSpan tick)
        {
            ArgumentNullException.ThrowIfNull(lasts);
            var share = Math.Sqrt(tick / dayLength);
            var moved = new List<KeyValuePair<string, decimal>>();
            foreach (var (securityId, last) in lasts)
            {
                var sigma = (this.volatilities.TryGetValue(securityId, out var daily) ? daily : defaultDailyVolatility) * share;
                var step = Math.Exp((sigma * this.Normal()) - (sigma * sigma / 2));
                var next = Math.Max(0.01m, Math.Round(last * (decimal)step, 2, MidpointRounding.ToEven));
                moved.Add(new KeyValuePair<string, decimal>(securityId, next));
            }

            return moved;
        }

        private double Normal()
        {
            // Box-Muller: two uniform numbers make one normal one.
            var u = 1.0 - random.NextDouble();
            var v = random.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
        }
    }
}
