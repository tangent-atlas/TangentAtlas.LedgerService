// <copyright file="Preview.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// What a portfolio's settings would have done: its mix of holdings (rebalanced to their percents every day), fully
    /// invested or under the thermostat, from a day to the last close held.  As the ledger trades it: at each day's close
    /// the share invested is set from the returns through the close before (what is known at 3:45 pm), and earns the next
    /// day's return; the cash earns nothing, as Play Money's does; no trading costs and no rounding to whole shares.  Scored
    /// by the same formulas as the ledger's accounts, the risk-free rate the 13-week Treasury bill's.
    /// </summary>
    public static class Preview
    {
        /// <summary>
        /// Works out a portfolio's history.
        /// </summary>
        /// <param name="mix">Each holding's history and its percent of what is invested.</param>
        /// <param name="volatilityTarget">The thermostat's target; null for fully invested.</param>
        /// <param name="window">The thermostat's window of daily returns.</param>
        /// <param name="riskFreeRates">The risk-free rate a year, by day.</param>
        /// <param name="from">The first day to include.</param>
        /// <param name="startingValue">The value it starts with.</param>
        /// <returns>The history and its figures.</returns>
        public static PreviewResult Run(
            IReadOnlyList<(TickerHistory History, decimal Percent)> mix,
            decimal? volatilityTarget,
            int window,
            IReadOnlyDictionary<DateOnly, decimal> riskFreeRates,
            DateOnly from,
            decimal startingValue)
        {
            ArgumentNullException.ThrowIfNull(mix);
            ArgumentNullException.ThrowIfNull(riskFreeRates);
            var returns = Thermostat.MixReturns(mix.Select(item => (item.History.TotalReturns(), item.Percent)).ToArray());
            return Run(returns, volatilityTarget, window, riskFreeRates, from, startingValue);
        }

        /// <summary>Works out a portfolio's history from its mix's daily returns (worked out once for many settings).</summary>
        /// <param name="mixReturns">The mix's daily returns, oldest first.</param>
        /// <param name="volatilityTarget">The thermostat's target; null for fully invested.</param>
        /// <param name="window">The thermostat's window of daily returns.</param>
        /// <param name="riskFreeRates">The risk-free rate a year, by day.</param>
        /// <param name="from">The first day to include.</param>
        /// <param name="startingValue">The value it starts with.</param>
        /// <returns>The history and its figures.</returns>
        public static PreviewResult Run(
            IReadOnlyList<(DateOnly Date, double Return)> mixReturns,
            decimal? volatilityTarget,
            int window,
            IReadOnlyDictionary<DateOnly, decimal> riskFreeRates,
            DateOnly from,
            decimal startingValue)
        {
            ArgumentNullException.ThrowIfNull(mixReturns);
            ArgumentNullException.ThrowIfNull(riskFreeRates);
            var empty = new PerformanceFigures(0, null, null, null, null, null);
            if (window < 2)
            {
                window = Thermostat.DefaultWindow;
            }

            // The first day: on or after From, and, under a target, with a full window known the close before.
            var first = Array.FindIndex(mixReturns.ToArray(), item => item.Date >= from);
            if (volatilityTarget is not null)
            {
                first = Math.Max(first, window + 1);
            }

            if (first < 0 || first >= mixReturns.Count)
            {
                var reason = volatilityTarget is null
                    ? "There is no history for these holdings in the period."
                    : $"The thermostat needs {window} daily returns before the period starts; there aren't enough.";
                return new PreviewResult(null, null, startingValue, null, empty, null, [], reason);
            }

            var rates = riskFreeRates.OrderBy(pair => pair.Key).ToArray();
            var portfolio = new List<double>();
            var riskFree = new List<double>();
            var values = new List<(DateOnly, decimal)> { (mixReturns[first - 1 < 0 ? 0 : first - 1].Date, startingValue) };
            var value = (double)startingValue;
            var invested = 0m;
            var window0 = new double[window];
            for (var index = first; index < mixReturns.Count; index++)
            {
                var share = 1m;
                if (volatilityTarget is { } target)
                {
                    // Known at 3:45 pm the day before: the returns through the close before that.
                    for (var k = 0; k < window; k++)
                    {
                        window0[k] = mixReturns[index - 1 - window + k].Return;
                    }

                    share = Thermostat.ShareFor(target, Thermostat.VolatilityOf(window0));
                }

                var day = mixReturns[index].Date;
                var result = (double)share * mixReturns[index].Return;
                portfolio.Add(result);
                riskFree.Add((double)(RateBefore(rates, day) / Performance.MarketDaysAYear));
                value *= 1d + result;
                values.Add((day, Math.Round((decimal)value, 2)));
                invested += share;
            }

            return new PreviewResult(
                mixReturns[first].Date,
                mixReturns[^1].Date,
                startingValue,
                values[^1].Item2,
                Performance.Measure(portfolio, riskFree),
                Math.Round(invested / portfolio.Count, 4),
                values,
                null);
        }

        /// <summary>The rate on the last day before a day (as the ledger's accounts use it); zero without one.</summary>
        private static decimal RateBefore(KeyValuePair<DateOnly, decimal>[] rates, DateOnly day)
        {
            int low = 0, high = rates.Length - 1, found = -1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                if (rates[middle].Key < day)
                {
                    found = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return found >= 0 ? rates[found].Value : 0m;
        }
    }
}
