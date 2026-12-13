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
    /// What a portfolio's settings would have done: an account of the starting value held as a real broker holds it, by
    /// pre-registration §20's rules, as the forward test holds it (<see cref="ThermostatPortfolio"/>), from a day to the last
    /// close held.  Whole shares at the closing price; dividends in cash; splits on the shares held.  At each close the
    /// thermostat measures the stocks actually held over the last 21 daily returns, through that close; past its two-point
    /// band every holding is traded to the new share, otherwise the share drifts and a holding is traded back only when it
    /// is more than 0.5% of the portfolio off its weight.  The SEC fee is paid on sales; the reserve earns its own return
    /// (cash earns nothing, as Play Money's does).  Scored by the same formulas as the ledger's accounts, the risk-free rate
    /// the 13-week Treasury bill's.
    /// </summary>
    public static class Preview
    {
        /// <summary>
        /// Works out a mix's history: its holdings' percents of what is invested, held from the first day they all trade.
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
            var bars = mix.ToDictionary(item => item.History.Ticker, item => DailyBar.Of(item.History), StringComparer.Ordinal);
            var period = new PreviewPeriod(DateOnly.MinValue, mix.ToDictionary(item => item.History.Ticker, item => item.Percent, StringComparer.Ordinal));
            return Run([period], bars, volatilityTarget, window, riskFreeRates, from, startingValue);
        }

        /// <summary>
        /// Works out a portfolio's history: periods of Constant Weights (a personal index's quarters, or one mix), run by §20's
        /// rules.  The preview starts at the first period's start, once every one of its holdings has a window of returns
        /// before it (seeded with the weights' mix, as the backtests seed it); a later period is a rebalance at its start's
        /// close.  A holding without a price yet is left out of a period; a day without a close is a day its price held.
        /// With a reserve that moves, the thermostat blends the two (founder, December 7, 2026), and on a day no blend can
        /// meet the target there is no history (dashes on the page), with the reason.
        /// </summary>
        /// <param name="periods">The periods, oldest first.</param>
        /// <param name="bars">Each ticker's market days: its close, total return, dividends and splits.</param>
        /// <param name="volatilityTarget">The thermostat's target; null for fully invested.</param>
        /// <param name="window">The thermostat's window of daily returns.</param>
        /// <param name="riskFreeRates">The risk-free rate a year, by day.</param>
        /// <param name="from">The first day to include.</param>
        /// <param name="startingValue">The value it starts with.</param>
        /// <param name="reserveReturns">The reserve asset's daily returns; null for cash.  Only the days it has count.</param>
        /// <param name="reserveName">What to call the reserve asset in the reason (its ticker).</param>
        /// <returns>The history and its figures.</returns>
        public static PreviewResult Run(
            IReadOnlyList<PreviewPeriod> periods,
            IReadOnlyDictionary<string, IReadOnlyDictionary<DateOnly, DailyBar>> bars,
            decimal? volatilityTarget,
            int window,
            IReadOnlyDictionary<DateOnly, decimal> riskFreeRates,
            DateOnly from,
            decimal startingValue,
            IReadOnlyDictionary<DateOnly, double>? reserveReturns = null,
            string? reserveName = null)
        {
            ArgumentNullException.ThrowIfNull(periods);
            ArgumentNullException.ThrowIfNull(bars);
            ArgumentNullException.ThrowIfNull(riskFreeRates);
            var empty = new PerformanceFigures(0, null, null, null, null, null);
            if (window < 2)
            {
                window = Thermostat.DefaultWindow;
            }

            string NoHistory() => volatilityTarget is null
                ? "There is no history for these holdings in the period."
                : $"The thermostat needs {window} daily returns before the period starts; there aren't enough.";

            var tickers = periods.SelectMany(period => period.Values.Where(pair => pair.Value > 0m).Select(pair => pair.Key)).Where(bars.ContainsKey).Distinct(StringComparer.Ordinal).ToArray();
            var days = tickers.SelectMany(ticker => bars[ticker].Keys).Distinct().Where(day => reserveReturns is null || reserveReturns.ContainsKey(day)).Order().ToArray();
            if (periods.Count == 0 || days.Length == 0)
            {
                return new PreviewResult(null, null, startingValue, null, empty, null, [], NoHistory());
            }

            var firstReturn = tickers.ToDictionary(ticker => ticker, ticker => Array.FindIndex(days, day => bars[ticker].ContainsKey(day)), StringComparer.Ordinal);
            int StartOf(PreviewPeriod period) => period.Start <= days[0] ? 0 : Array.FindIndex(days, day => day >= period.Start) is var found and >= 0 ? found : days.Length;
            Dictionary<string, double> Weights(PreviewPeriod period, int index) =>
                period.Values.Where(pair => pair.Value > 0m && firstReturn.TryGetValue(pair.Key, out var first) && first >= 0 && first <= index).ToDictionary(pair => pair.Key, pair => (double)pair.Value, StringComparer.Ordinal);

            // The start: the first period's, once each of its holdings has the window of returns the thermostat needs.
            var held = periods[0].Values.Where(pair => pair.Value > 0m).Select(pair => pair.Key).ToArray();
            if (held.Any(ticker => !firstReturn.TryGetValue(ticker, out var first) || first < 0))
            {
                return new PreviewResult(null, null, startingValue, null, empty, null, [], NoHistory());
            }

            var latest = held.Max(ticker => firstReturn[ticker]);
            var start = Math.Max(StartOf(periods[0]), volatilityTarget is null ? latest : latest + window - 1);
            var opening = periods.LastOrDefault(period => StartOf(period) <= start) ?? periods[0];
            var firstDay = Math.Max(Array.FindIndex(days, day => day >= from) is var asked and >= 0 ? asked : days.Length, start + 1);
            if (start >= days.Length || firstDay >= days.Length)
            {
                return new PreviewResult(null, null, startingValue, null, empty, null, [], NoHistory());
            }

            // Each ticker's last close, and the day's corporate actions.
            var closes = tickers.ToDictionary(ticker => ticker, _ => 0d, StringComparer.Ordinal);
            var dividends = new Dictionary<string, double>(StringComparer.Ordinal);
            var splits = new Dictionary<string, double>(StringComparer.Ordinal);
            void Move(int index)
            {
                dividends.Clear();
                splits.Clear();
                foreach (var ticker in tickers)
                {
                    if (bars[ticker].TryGetValue(days[index], out var bar))
                    {
                        closes[ticker] = bar.Close;
                        if (bar.Dividend != 0d)
                        {
                            dividends[ticker] = bar.Dividend;
                        }

                        if (bar.Split != 1d)
                        {
                            splits[ticker] = bar.Split;
                        }
                    }
                }
            }

            for (var index = 0; index <= start; index++)
            {
                Move(index);
            }

            // Seeded with the weights' mix over the window, as the backtests seed it.
            var weights = Weights(opening, start);
            var total = weights.Values.Sum();
            var seedDays = Enumerable.Range(Math.Max(0, start - window + 1), Math.Min(window, start + 1)).ToArray();
            var portfolio = new ThermostatPortfolio(weights, volatilityTarget, (double)startingValue, reserveReturns is not null, window);
            portfolio.Seed(
                seedDays.Select(index => weights.Sum(pair => (bars[pair.Key].TryGetValue(days[index], out var bar) ? bar.Return : 0d) * pair.Value / total)),
                reserveReturns is null ? null : seedDays.Select(index => reserveReturns[days[index]]));
            string Unreachable(DateOnly day) => $"No blend of the stocks and {reserveName ?? "the reserve asset"} runs at or under the target: on {day:yyyy-MM-dd} no share in stocks would have kept it there.";
            if (!portfolio.Start(closes))
            {
                return new PreviewResult(null, null, startingValue, null, empty, null, [], Unreachable(days[start]));
            }

            var rebalances = periods.Where(period => StartOf(period) > start && StartOf(period) < days.Length).ToDictionary(StartOf);
            var value = new double[days.Length];
            var share = new double[days.Length];
            value[start] = portfolio.Value(closes);
            for (var index = start + 1; index < days.Length; index++)
            {
                Move(index);
                if (!portfolio.Close(closes, reserveReturns?[days[index]] ?? 0d, dividends, splits))
                {
                    return new PreviewResult(null, null, startingValue, null, empty, null, [], Unreachable(days[index]));
                }

                if (rebalances.TryGetValue(index, out var period))
                {
                    portfolio.Rebalance(Weights(period, index), closes);
                }

                value[index] = portfolio.Value(closes);
                share[index] = portfolio.StockShare(closes);
            }

            var rates = riskFreeRates.OrderBy(pair => pair.Key).ToArray();
            var daily = new List<double>();
            var riskFree = new List<double>();
            var values = new List<(DateOnly, decimal)> { (days[firstDay - 1], startingValue) };
            for (var index = firstDay; index < days.Length; index++)
            {
                daily.Add((value[index] / value[index - 1]) - 1d);
                riskFree.Add((double)(RateBefore(rates, days[index]) / Performance.MarketDaysAYear));
                values.Add((days[index], Math.Round(startingValue * (decimal)(value[index] / value[firstDay - 1]), 2)));
            }

            return new PreviewResult(
                days[firstDay],
                days[^1],
                startingValue,
                values[^1].Item2,
                Performance.Measure(daily, riskFree),
                Math.Round((decimal)share[firstDay..].Average(), 4),
                values,
                null,
                Math.Round((decimal)share[^1], 4));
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
