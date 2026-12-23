// <copyright file="InvestedShares.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// The thermostat's measure for a personal index in one currency (pre-registration §20, founder December 5–7): the
    /// largest share in stocks whose blend with the reserve asset runs at or under the volatility target, from the last 21
    /// daily total returns of the stocks the pool held (each day's return on the holdings at the close before, as the
    /// backtests and the forward test measure them; the members at their weights on a day nothing was held) and of the
    /// reserve.  It changes once a close or a fill, and at the run, when the day's prices stand in for its closes.
    /// </summary>
    public static class InvestedShares
    {
        /// <summary>Measures the share.</summary>
        /// <param name="portfolioId">The portfolio.</param>
        /// <param name="currency">The currency.</param>
        /// <param name="target">The volatility target.</param>
        /// <param name="members">The members' tickers and weights.</param>
        /// <param name="reserveTicker">The reserve asset's ticker, when it is a security in this currency; null for cash.</param>
        /// <param name="closes">Closing prices.</param>
        /// <param name="dividends">Cash dividends.</param>
        /// <param name="splits">Splits.</param>
        /// <param name="held">The stocks the pool held: each ticker's quantity at the end of each day it changed, one timeline per
        /// account and asset; empty for the members at their weights.</param>
        /// <returns>The share, or why there is none.</returns>
        public static InvestedShare Measure(
            Guid portfolioId,
            string currency,
            decimal target,
            IReadOnlyList<(string Ticker, decimal Weight)> members,
            string? reserveTicker,
            IEnumerable<ClosingPriceFact> closes,
            IEnumerable<DividendFact> dividends,
            IEnumerable<SplitFact> splits,
            IReadOnlyList<(string Ticker, IReadOnlyList<(DateOnly Day, decimal Quantity)> Timeline)>? held = null)
        {
            ArgumentNullException.ThrowIfNull(members);
            ArgumentNullException.ThrowIfNull(closes);
            ArgumentNullException.ThrowIfNull(dividends);
            ArgumentNullException.ThrowIfNull(splits);

            // A target of zero is all in the reserve, whatever was measured (founder, December 6).
            if (target <= 0m || members.Count == 0)
            {
                return new InvestedShare(portfolioId, currency, 0m, null, null, null, null, null, false);
            }

            var closeList = closes as IReadOnlyCollection<ClosingPriceFact> ?? closes.ToArray();
            var dividendList = dividends as IReadOnlyCollection<DividendFact> ?? dividends.ToArray();
            var splitList = splits as IReadOnlyCollection<SplitFact> ?? splits.ToArray();
            var series = members.Select(member => (HistoryOf(member.Ticker, currency, closeList, dividendList, splitList).TotalReturns(), member.Weight)).ToArray();

            // Whatever returns there are, up to the window (founder, December 2): the measure settles as days come in.
            var mixed = Thermostat.MixReturns(series);
            IReadOnlyDictionary<DateOnly, double>? reserveReturns = null;
            if (reserveTicker is not null)
            {
                reserveReturns = HistoryOf(reserveTicker, currency, closeList, dividendList, splitList).TotalReturns();
                mixed = mixed.Where(item => reserveReturns.ContainsKey(item.Date)).ToArray();
            }

            mixed = SleeveOf(mixed, held ?? [], currency, closeList, dividendList, splitList);
            if (mixed.Count < 2)
            {
                var why = reserveTicker is null
                    ? $"Its volatility needs 2 daily returns of every holding; there are {mixed.Count}."
                    : $"Its volatility needs 2 daily returns of every holding and of {reserveTicker}, its reserve asset; there are {mixed.Count}.";
                return new InvestedShare(portfolioId, currency, null, null, mixed.Count > 0 ? mixed[^1].Date : null, why, null, null, false);
            }

            var last = mixed.Skip(Math.Max(0, mixed.Count - Thermostat.DefaultWindow)).ToArray();
            var stocks = Thermostat.VolatilityOf(last.Select(item => item.Return).ToArray());
            var measured = Rounded(stocks);
            if (reserveReturns is null)
            {
                return new InvestedShare(portfolioId, currency, Thermostat.ShareFor(target, stocks), measured, last[^1].Date, null, 0m, null, false);
            }

            var reserveSeries = last.Select(item => reserveReturns[item.Date]).ToArray();
            var reserveVolatility = Thermostat.VolatilityOf(reserveSeries);
            var correlation = Thermostat.CorrelationOf(last.Select(item => item.Return).ToArray(), reserveSeries);
            var share = Thermostat.ShareFor(target, stocks, reserveVolatility, correlation);
            return share is null
                ? new InvestedShare(
                    portfolioId,
                    currency,
                    null,
                    measured,
                    last[^1].Date,
                    string.Create(CultureInfo.InvariantCulture, $"No blend of its stocks and {reserveTicker}, its reserve asset, runs at or under its {target * 100m:0.##}% target: {reserveTicker} alone moved {reserveVolatility * 100d:0.0}% a year."),
                    Rounded(reserveVolatility),
                    Rounded(correlation),
                    true)
                : new InvestedShare(portfolioId, currency, share, measured, last[^1].Date, null, Rounded(reserveVolatility), Rounded(correlation), false);
        }

        /// <summary>The closes, with a day's prices standing in for its closes until they are published.</summary>
        /// <param name="closes">Closing prices.</param>
        /// <param name="days">The day's prices, if the run is due.</param>
        /// <returns>The closes to measure.</returns>
        public static IReadOnlyCollection<ClosingPriceFact> WithDayPrices(IEnumerable<ClosingPriceFact> closes, IEnumerable<DayPrices> days)
        {
            ArgumentNullException.ThrowIfNull(closes);
            ArgumentNullException.ThrowIfNull(days);
            var published = closes as IReadOnlyCollection<ClosingPriceFact> ?? closes.ToArray();
            var standIns = days.SelectMany(day => day.Closes).ToArray();
            if (standIns.Length == 0)
            {
                return published;
            }

            var known = published.Where(close => close.Date == standIns[0].Date).Select(close => (close.Scheme, close.Code, close.Currency)).ToHashSet();
            return [.. published, .. standIns.Where(price => !known.Contains((price.Scheme, price.Code, price.Currency)))];
        }

        /// <summary>
        /// The stocks a pool held, from its posted lines: each account's quantity of each stock (not cash, not the reserve
        /// asset, with a ticker) at the end of each market day it changed.
        /// </summary>
        /// <param name="posted">The posted lines.</param>
        /// <param name="members">The pool's accounts.</param>
        /// <param name="stocks">The assets in the currency that aren't cash.</param>
        /// <param name="tickers">Ticker symbols.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset.</param>
        /// <returns>The timelines.</returns>
        public static IReadOnlyList<(string Ticker, IReadOnlyList<(DateOnly Day, decimal Quantity)> Timeline)> HeldOf(
            IEnumerable<Holdings.PostedLines> posted,
            IEnumerable<PoolMember> members,
            IEnumerable<AssetFact> stocks,
            IEnumerable<SymbolFact> tickers,
            Guid? reserveAssetId)
        {
            ArgumentNullException.ThrowIfNull(posted);
            var accounts = members.Select(member => member.AccountId).ToHashSet();
            var tickerOf = stocks.Where(asset => asset.AssetId != reserveAssetId)
                .Select(asset => (asset.AssetId, Ticker: tickers.Where(symbol => symbol.NodeId == asset.AssetId).Select(symbol => symbol.Code).Min()))
                .Where(pair => pair.Ticker is not null)
                .ToDictionary(pair => pair.AssetId, pair => pair.Ticker!);
            return posted.SelectMany(set => set.Lines)
                .Where(line => accounts.Contains(line.AccountId) && tickerOf.ContainsKey(line.AssetId))
                .GroupBy(line => (line.AccountId, line.AssetId))
                .Select(group => (tickerOf[group.Key.AssetId], (IReadOnlyList<(DateOnly Day, decimal Quantity)>)TimelineOf(group)))
                .ToArray();
        }

        private static List<(DateOnly Day, decimal Quantity)> TimelineOf(IEnumerable<Holdings.PostedLine> lines)
        {
            var timeline = new List<(DateOnly Day, decimal Quantity)>();
            var quantity = 0m;
            foreach (var line in lines.OrderBy(line => line.EffectiveTime).ThenBy(line => line.SourceSequence ?? 0).ThenBy(line => line.Sequence).ThenBy(line => line.ItemNumber))
            {
                quantity = line.Effect == LineEffect.SetTo ? line.Quantity : quantity + line.Quantity;
                var day = TradingWindow.DayOf(line.EffectiveTime);
                if (timeline.Count > 0 && timeline[^1].Day == day)
                {
                    timeline[^1] = (day, quantity);
                }
                else
                {
                    timeline.Add((day, quantity));
                }
            }

            return timeline;
        }

        /// <summary>Each day's return on the stocks held at the close before (the mix's, on a day nothing was held, or a close is missing).</summary>
        private static IReadOnlyList<(DateOnly Date, double Return)> SleeveOf(
            IReadOnlyList<(DateOnly Date, double Return)> mixed,
            IReadOnlyList<(string Ticker, IReadOnlyList<(DateOnly Day, decimal Quantity)> Timeline)> held,
            string currency,
            IReadOnlyCollection<ClosingPriceFact> closes,
            IReadOnlyCollection<DividendFact> dividends,
            IReadOnlyCollection<SplitFact> splits)
        {
            if (held.Count == 0)
            {
                return mixed;
            }

            var histories = held.Select(item => item.Ticker).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(ticker => ticker, ticker => HistoryOf(ticker, currency, closes, dividends, splits), StringComparer.OrdinalIgnoreCase);
            var returns = histories.ToDictionary(pair => pair.Key, pair => pair.Value.TotalReturns(), StringComparer.OrdinalIgnoreCase);
            var sleeve = mixed.ToArray();
            for (var index = 1; index < sleeve.Length; index++)
            {
                var before = mixed[index - 1].Date;
                var day = mixed[index].Date;
                double atClose = 0d, now = 0d;
                var complete = true;
                foreach (var (ticker, timeline) in held)
                {
                    var quantity = QuantityAt(timeline, before);
                    if (quantity == 0m)
                    {
                        continue;
                    }

                    if (!histories[ticker].Closes.TryGetValue(before, out var close))
                    {
                        complete = false;
                        break;
                    }

                    var value = (double)(quantity * close);
                    atClose += value;
                    now += value * (1d + returns[ticker].GetValueOrDefault(day));
                }

                if (complete && atClose > 0d)
                {
                    sleeve[index] = (day, (now / atClose) - 1d);
                }
            }

            return sleeve;
        }

        private static decimal QuantityAt(IReadOnlyList<(DateOnly Day, decimal Quantity)> timeline, DateOnly day)
        {
            var quantity = 0m;
            foreach (var (changed, after) in timeline)
            {
                if (changed > day)
                {
                    break;
                }

                quantity = after;
            }

            return quantity;
        }

        private static decimal? Rounded(double value) => double.IsFinite(value) ? Math.Round((decimal)value, 6, MidpointRounding.ToEven) : null;

        private static TickerHistory HistoryOf(string ticker, string currency, IEnumerable<ClosingPriceFact> closes, IEnumerable<DividendFact> dividends, IEnumerable<SplitFact> splits) =>
            new(
                ticker,
                closes
                    .Where(close => close.Scheme == SymbolScheme.Ticker && string.Equals(close.Code, ticker, StringComparison.OrdinalIgnoreCase) && close.Currency == currency)
                    .GroupBy(close => close.Date)
                    .ToDictionary(group => group.Key, group => group.OrderByDescending(close => close.AsOf).First().Close),
                dividends
                    .Where(dividend => dividend.Scheme == SymbolScheme.Ticker && string.Equals(dividend.Code, ticker, StringComparison.OrdinalIgnoreCase))
                    .GroupBy(dividend => dividend.ExDate)
                    .ToDictionary(group => group.Key, group => group.Sum(dividend => dividend.Amount)),
                splits
                    .Where(split => split.Scheme == SymbolScheme.Ticker && string.Equals(split.Code, ticker, StringComparison.OrdinalIgnoreCase) && split.Ratio > 0m)
                    .GroupBy(split => split.Date)
                    .ToDictionary(group => group.Key, group => group.Aggregate(1m, (product, split) => product * split.Ratio)));
    }
}
