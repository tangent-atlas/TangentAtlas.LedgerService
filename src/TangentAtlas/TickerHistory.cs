// <copyright file="TickerHistory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>One ticker's market history: closes as traded, cash dividends by ex-date, and splits by date.</summary>
    /// <param name="Ticker">The ticker.</param>
    /// <param name="Closes">Its closes, by market day.</param>
    /// <param name="Dividends">Its cash dividends per share, by ex-date.</param>
    /// <param name="Splits">Its split ratios, by the date they take effect.</param>
    public sealed record TickerHistory(string Ticker, IReadOnlyDictionary<DateOnly, decimal> Closes, IReadOnlyDictionary<DateOnly, decimal> Dividends, IReadOnlyDictionary<DateOnly, decimal> Splits)
    {
        /// <summary>
        /// The daily total returns: a holder of one share at a close has the split's ratio of shares at the next, and the
        /// dividend for each share he held, so neither looks like a drop.
        /// </summary>
        /// <returns>Each market day's return, by day (the first close has none).</returns>
        public IReadOnlyDictionary<DateOnly, double> TotalReturns()
        {
            var list = this.Closes.Where(pair => pair.Value > 0m).OrderBy(pair => pair.Key).ToArray();
            var returns = new Dictionary<DateOnly, double>();
            for (var index = 1; index < list.Length; index++)
            {
                var (before, beforeClose) = (list[index - 1].Key, list[index - 1].Value);
                var (after, afterClose) = (list[index].Key, list[index].Value);
                var ratio = this.Splits.Where(pair => pair.Key > before && pair.Key <= after && pair.Value > 0m).Aggregate(1m, (product, pair) => product * pair.Value);
                var dividend = this.Dividends.Where(pair => pair.Key > before && pair.Key <= after).Sum(pair => pair.Value);
                returns[after] = (double)(((afterClose * ratio) + dividend) / beforeClose) - 1d;
            }

            return returns;
        }
    }
}
