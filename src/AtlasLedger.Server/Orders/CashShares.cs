// <copyright file="CashShares.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A personal index's share in stocks, from the tenant's facts: the shared thermostat
    /// (<see cref="AtlasLedger.Model.Thermostat"/>, the same function the website's preview runs) applied to the model's
    /// stocks and its reserve asset, measured from the closes alone, so it changes once a day, when a close arrives, never on
    /// a tick.  Only a personal index has a thermostat (founder, December 6, 2026); its setting and its reserve asset are on
    /// its IndexModel row.
    /// </summary>
    public static class CashShares
    {
        /// <summary>
        /// Measures a personal index's share in stocks in one currency.
        /// </summary>
        /// <param name="index">The personal index: its target.</param>
        /// <param name="portfolioId">The portfolio it governs, which this measure is for.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset; null for its broker's cash, which doesn't move.</param>
        /// <param name="weights">Its lines (the stocks).</param>
        /// <param name="assets">The tenant's assets (cash lines are left out of the mix).</param>
        /// <param name="symbols">The tenant's symbols (each asset's ticker).</param>
        /// <param name="closes">Closing prices.</param>
        /// <param name="dividends">Cash dividends.</param>
        /// <param name="splits">Splits.</param>
        /// <param name="currency">Measure only the lines in this currency; null for all of them.</param>
        /// <returns>The share, or why it can't be measured or reached.</returns>
        public static CashShare Measure(
            IndexModelFact index,
            Guid portfolioId,
            Guid? reserveAssetId,
            IEnumerable<WeightFact> weights,
            IEnumerable<AssetFact> assets,
            IEnumerable<SymbolFact> symbols,
            IEnumerable<ClosingPriceFact> closes,
            IEnumerable<DividendFact> dividends,
            IEnumerable<SplitFact> splits,
            string? currency = null)
        {
            ArgumentNullException.ThrowIfNull(index);
            ArgumentNullException.ThrowIfNull(weights);
            ArgumentNullException.ThrowIfNull(assets);
            ArgumentNullException.ThrowIfNull(symbols);
            ArgumentNullException.ThrowIfNull(closes);
            ArgumentNullException.ThrowIfNull(dividends);
            ArgumentNullException.ThrowIfNull(splits);
            var target = index.VolatilityTarget;
            const int Window = AtlasLedger.Model.Thermostat.DefaultWindow;
            var assetById = assets.ToDictionary(asset => asset.AssetId);

            // A target of zero is all in the reserve, whatever was measured (founder, December 6).
            if (target <= 0m)
            {
                return new CashShare(portfolioId, 0m, null, null, null);
            }

            var mix = weights
                .Where(weight => weight.ModelId == index.ModelId && weight.Fraction > 0m && weight.AssetId != reserveAssetId && assetById.TryGetValue(weight.AssetId, out var asset) && asset.AssetType != AssetType.Cash && (currency is null || asset.QuoteCurrency == currency))
                .ToArray();
            if (mix.Length == 0)
            {
                return new CashShare(portfolioId, 0m, null, null, null);   // no stocks: all in the reserve
            }

            var tickerOf = symbols.Where(symbol => symbol.Scheme == SymbolScheme.Ticker).GroupBy(symbol => symbol.NodeId).ToDictionary(group => group.Key, group => group.Min(symbol => symbol.Code)!);
            var series = new List<(IReadOnlyDictionary<DateOnly, double> Returns, decimal Fraction)>();
            foreach (var weight in mix)
            {
                if (!tickerOf.TryGetValue(weight.AssetId, out var ticker))
                {
                    return new CashShare(portfolioId, null, null, null, "A holding in its weights has no ticker to measure it by.");
                }

                series.Add((HistoryOf(ticker, assetById[weight.AssetId].QuoteCurrency, closes, dividends, splits).TotalReturns(), weight.Fraction!.Value));
            }

            // Whatever returns there are, up to the window (founder, December 2: no minimum; the measure is noisy at first and
            // settles as days come in).  A standard deviation needs two.
            var mixed = AtlasLedger.Model.Thermostat.MixReturns(series);

            // The reserve asset, when it is a security in this currency that moves: measured on the same days as the stocks.
            // Cash (or a reserve in another currency, where this currency's remainder is cash) doesn't move.
            IReadOnlyDictionary<DateOnly, double>? reserveReturns = null;
            string? reserveName = null;
            if (reserveAssetId is { } reserveId && assetById.TryGetValue(reserveId, out var reserve) && reserve.AssetType != AssetType.Cash && (currency is null || reserve.QuoteCurrency == currency))
            {
                if (!tickerOf.TryGetValue(reserve.AssetId, out var reserveTicker))
                {
                    return new CashShare(portfolioId, null, null, null, "Its reserve asset has no ticker to measure it by.");
                }

                reserveName = reserveTicker;
                reserveReturns = HistoryOf(reserveTicker, reserve.QuoteCurrency, closes, dividends, splits).TotalReturns();
                mixed = mixed.Where(item => reserveReturns.ContainsKey(item.Date)).ToArray();
            }

            if (mixed.Count < 2)
            {
                var why = reserveName is null
                    ? $"Its volatility needs 2 daily returns of every holding; there are {mixed.Count}."
                    : $"Its volatility needs 2 daily returns of every holding and of {reserveName}, its reserve asset; there are {mixed.Count}.";
                return new CashShare(portfolioId, null, null, mixed.Count > 0 ? mixed[^1].Date : null, why);
            }

            var last = mixed.Skip(Math.Max(0, mixed.Count - Window)).ToArray();
            var stocks = AtlasLedger.Model.Thermostat.VolatilityOf(last.Select(item => item.Return).ToArray());
            var measured = double.IsFinite(stocks) && stocks > 0d ? Math.Round((decimal)stocks, 6, MidpointRounding.ToEven) : (decimal?)null;
            if (reserveReturns is null)
            {
                return new CashShare(portfolioId, AtlasLedger.Model.Thermostat.ShareFor(target, stocks), measured, last[^1].Date, null, ReserveVolatility: 0m);
            }

            var reserveSeries = last.Select(item => reserveReturns[item.Date]).ToArray();
            var reserveVolatility = AtlasLedger.Model.Thermostat.VolatilityOf(reserveSeries);
            var correlation = AtlasLedger.Model.Thermostat.CorrelationOf(last.Select(item => item.Return).ToArray(), reserveSeries);
            var share = AtlasLedger.Model.Thermostat.ShareFor(target, stocks, reserveVolatility, correlation);
            var reserveMeasured = double.IsFinite(reserveVolatility) ? Math.Round((decimal)reserveVolatility, 6, MidpointRounding.ToEven) : (decimal?)null;
            var correlationMeasured = double.IsFinite(correlation) ? Math.Round((decimal)correlation, 6, MidpointRounding.ToEven) : (decimal?)null;
            return share is null
                ? new CashShare(
                    portfolioId,
                    null,
                    measured,
                    last[^1].Date,
                    string.Create(CultureInfo.InvariantCulture, $"No blend of its stocks and {reserveName}, its reserve asset, runs at or under its {target * 100m:0.##}% target: {reserveName} alone moved {reserveVolatility * 100d:0.0}% a year."),
                    reserveMeasured,
                    correlationMeasured,
                    IsUnreachable: true)
                : new CashShare(portfolioId, share, measured, last[^1].Date, null, reserveMeasured, correlationMeasured);
        }

        /// <summary>
        /// Measures a personal index's share in stocks in each currency it names a security in.
        /// </summary>
        /// <param name="index">The personal index.</param>
        /// <param name="portfolioId">The portfolio it governs.</param>
        /// <param name="reserveAssetId">The portfolio's reserve asset; null for its broker's cash.</param>
        /// <param name="weights">Its lines.</param>
        /// <param name="assets">The tenant's assets.</param>
        /// <param name="symbols">The tenant's symbols.</param>
        /// <param name="closes">Closing prices.</param>
        /// <param name="dividends">Cash dividends.</param>
        /// <param name="splits">Splits.</param>
        /// <returns>The shares.</returns>
        public static CashShareSet MeasureAll(
            IndexModelFact index,
            Guid portfolioId,
            Guid? reserveAssetId,
            IEnumerable<WeightFact> weights,
            IEnumerable<AssetFact> assets,
            IEnumerable<SymbolFact> symbols,
            IEnumerable<ClosingPriceFact> closes,
            IEnumerable<DividendFact> dividends,
            IEnumerable<SplitFact> splits)
        {
            ArgumentNullException.ThrowIfNull(index);
            ArgumentNullException.ThrowIfNull(weights);
            ArgumentNullException.ThrowIfNull(assets);
            var assetList = assets as IReadOnlyCollection<AssetFact> ?? assets.ToArray();
            var weightList = weights as IReadOnlyCollection<WeightFact> ?? weights.ToArray();
            var assetById = assetList.ToDictionary(asset => asset.AssetId);
            var currencies = weightList
                .Where(weight => weight.ModelId == index.ModelId && weight.AssetId != reserveAssetId && assetById.TryGetValue(weight.AssetId, out var asset) && asset.AssetType != AssetType.Cash)
                .Select(weight => assetById[weight.AssetId].QuoteCurrency)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal);
            return new CashShareSet(
                portfolioId,
                currencies.ToDictionary(currency => currency, currency => Measure(index, portfolioId, reserveAssetId, weightList, assetList, symbols, closes, dividends, splits, currency), StringComparer.Ordinal));
        }

        /// <summary>A ticker's history from the tenant's facts.</summary>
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
