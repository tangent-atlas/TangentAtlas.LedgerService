// <copyright file="DailyBar.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>A listing's market day, as a broker sees it: the close as traded, the day's total return, and its corporate actions.</summary>
    /// <param name="Close">The closing price, as traded.</param>
    /// <param name="Return">The total return since the close before (dividends and splits included).</param>
    /// <param name="Dividend">Cash per share whose ex-date is this day (zero for none).</param>
    /// <param name="Split">The shares after per share before, for a split taking effect this day (one for none).</param>
    public sealed record DailyBar(double Close, double Return, double Dividend = 0d, double Split = 1d)
    {
        /// <summary>A ticker's bars from its history: each market day after the first close.</summary>
        /// <param name="history">The history.</param>
        /// <returns>The bars, by day.</returns>
        public static IReadOnlyDictionary<DateOnly, DailyBar> Of(TickerHistory history)
        {
            ArgumentNullException.ThrowIfNull(history);
            var closes = history.Closes.Where(pair => pair.Value > 0m).OrderBy(pair => pair.Key).ToArray();
            var returns = history.TotalReturns();
            var bars = new Dictionary<DateOnly, DailyBar>();
            for (var index = 1; index < closes.Length; index++)
            {
                var (before, day) = (closes[index - 1].Key, closes[index].Key);
                var dividend = history.Dividends.Where(pair => pair.Key > before && pair.Key <= day).Sum(pair => pair.Value);
                var split = history.Splits.Where(pair => pair.Key > before && pair.Key <= day && pair.Value > 0m).Aggregate(1m, (product, pair) => product * pair.Value);
                bars[day] = new DailyBar((double)closes[index].Value, returns[day], (double)dividend, (double)split);
            }

            return bars;
        }

        /// <summary>Bars from total returns alone, for a series with no prices (a mix, or a test): the price is the growth of 100, with no dividends or splits.</summary>
        /// <param name="returns">The daily total returns.</param>
        /// <returns>The bars, by day.</returns>
        public static IReadOnlyDictionary<DateOnly, DailyBar> FromReturns(IReadOnlyDictionary<DateOnly, double> returns)
        {
            ArgumentNullException.ThrowIfNull(returns);
            var price = 100d;
            var bars = new Dictionary<DateOnly, DailyBar>();
            foreach (var (day, change) in returns.OrderBy(pair => pair.Key))
            {
                price *= 1d + change;
                bars[day] = new DailyBar(price, change);
            }

            return bars;
        }
    }
}
