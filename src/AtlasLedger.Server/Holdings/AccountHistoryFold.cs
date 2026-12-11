// <copyright file="AccountHistoryFold.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Jobs;

    /// <summary>
    /// Builds an account's history from its lines and the market's closes.  Ordinary code, called by the rules.
    /// </summary>
    public static class AccountHistoryFold
    {
        /// <summary>The market days in a year, for daily rates and annualizing.</summary>
        public const int MarketDaysAYear = 252;

        /// <summary>The code of the risk-free rate: the 13-week Treasury bill's coupon equivalent, from the Treasury's daily bill rates.</summary>
        public const string RiskFreeRate = "TBILL-13W";

        /// <summary>The returns an account needs before it is ranked: about a month of market days.</summary>
        public const int ReturnsToRank = 20;

        /// <summary>
        /// Builds the history.
        /// </summary>
        /// <param name="account">The account.</param>
        /// <param name="lines">Its posted lines (others are ignored).</param>
        /// <param name="assets">The tenant's assets.</param>
        /// <param name="symbols">The tenant's symbols.</param>
        /// <param name="closes">The closes loaded.</param>
        /// <param name="rates">The interest rates loaded.</param>
        /// <returns>The history.</returns>
        public static AccountHistory Build(
            AccountFact account,
            IEnumerable<PostedLine> lines,
            IEnumerable<AssetFact> assets,
            IEnumerable<SymbolFact> symbols,
            IEnumerable<ClosingPriceFact> closes,
            IEnumerable<InterestRateFact> rates,
            string currency = CurrencyCode.UnitedStatesDollar)
        {
            ArgumentNullException.ThrowIfNull(account);
            ArgumentNullException.ThrowIfNull(assets);
            var assetById = assets.ToDictionary(asset => asset.AssetId);

            // What it holds in this currency only: holdings in another currency are another history, never converted.
            var everything = lines.Where(line => line.AccountId == account.AccountId && line.Effect == LineEffect.Change).OrderBy(HoldingFold.ProcessingOrder).ToArray();
            var mine = everything.Where(line => assetById.TryGetValue(line.AssetId, out var asset) && string.Equals(asset.QuoteCurrency, currency, StringComparison.Ordinal)).ToArray();
            var tickerOf = symbols.Where(symbol => symbol.Scheme == SymbolScheme.Ticker).GroupBy(symbol => symbol.NodeId).ToDictionary(group => group.Key, group => group.Min(symbol => symbol.Code)!);
            var assetsOfTicker = tickerOf.GroupBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase).ToDictionary(group => group.Key, group => group.Select(pair => pair.Key).ToArray(), StringComparer.OrdinalIgnoreCase);
            var closesByTicker = closes
                .GroupBy(close => (close.Code, close.Currency))
                .ToDictionary(group => group.Key, group => new SortedList<DateOnly, decimal>(group.ToDictionary(close => close.Date, close => close.Close)));
            var rateByDate = new SortedList<DateOnly, decimal>(rates.Where(rate => rate.Code == RiskFreeRate).ToDictionary(rate => rate.Date, rate => rate.Rate));
            var gaps = new SortedSet<string>(StringComparer.Ordinal);

            if (mine.Length == 0)
            {
                return new AccountHistory(account.AccountId, [], Statistics(account.AccountId, [], gaps), currency);
            }

            // The days: every market day with a close loaded, from the first close at or after the first line through the last
            // close.  A line after a day's close belongs to the next close: an account opened (or first funded) after today's
            // close has no day today, rather than a day holding nothing with its deposit missing, which read "$0 grew to" on
            // the cards until the next close (founder, December 3 and 8).
            var start = mine[0].EffectiveTime;
            var days = closesByTicker.Values.SelectMany(list => list.Keys).Where(day => MarketCalendar.CloseTime(day) >= start).Distinct().Order().ToArray();
            var result = new List<AccountDay>(days.Length);
            decimal? previousValue = null;
            var index = 0;
            var quantities = new Dictionary<Guid, decimal>();
            foreach (var day in days)
            {
                // Apply the lines up to this day's close; the external ones are the day's flow.
                var close = MarketCalendar.CloseTime(day);
                var flow = 0m;
                var isFlowKnown = true;
                for (; index < mine.Length && mine[index].EffectiveTime <= close; index++)
                {
                    var line = mine[index];
                    quantities[line.AssetId] = quantities.GetValueOrDefault(line.AssetId) + line.Quantity;
                    if (line.IsExternal)
                    {
                        if (Worth(line.AssetId, line.Quantity, day) is { } worth)
                        {
                            flow += worth;
                        }
                        else
                        {
                            isFlowKnown = false;
                        }
                    }
                }

                decimal? value = 0m;
                foreach (var (assetId, quantity) in quantities)
                {
                    if (quantity == 0m)
                    {
                        continue;
                    }

                    value = Worth(assetId, quantity, day) is { } worth && value is { } sum ? sum + worth : null;
                }

                if (!isFlowKnown)
                {
                    value = null;
                }

                decimal? dayReturn = previousValue is > 0m && value is { } today ? ((today - flow) / previousValue.Value) - 1m : null;
                decimal? riskFree = rateByDate.Keys.LastOrDefault(date => date < day) is var rateDate && rateByDate.TryGetValue(rateDate, out var rate) ? rate / MarketDaysAYear : null;
                if (dayReturn is not null && riskFree is null)
                {
                    gaps.Add("No risk-free rate loaded for some days: their excess return counts it as 0.");
                }

                result.Add(new AccountDay(day, Round(value, 4), Round(flow, 4)!.Value, Round(dayReturn, 10), Round(riskFree, 10)));
                previousValue = value;
            }

            return new AccountHistory(account.AccountId, result, Statistics(account.AccountId, result, gaps), currency);

            decimal? Worth(Guid assetId, decimal quantity, DateOnly day)
            {
                if (!assetById.TryGetValue(assetId, out var asset))
                {
                    gaps.Add($"Asset {assetId} isn't known.");
                    return null;
                }

                if (asset.AssetType == AssetType.Cash)
                {
                    return quantity;
                }

                // The day's close, or the last before it (a halted stock keeps its last close).
                if (tickerOf.TryGetValue(assetId, out var ticker)
                    && closesByTicker.TryGetValue((ticker, asset.QuoteCurrency), out var list)
                    && LastOnOrBefore(list, day) is { } price)
                {
                    return quantity * asset.QuantityFactor * price * asset.PriceFactor;
                }

                gaps.Add($"No close loaded for {ticker ?? assetId.ToString()} on a day it was held.");
                return null;
            }
        }

        /// <summary>
        /// The statistics of a history.
        /// </summary>
        /// <returns>The statistics.</returns>
        /// <summary>
        /// An account's books in each currency it has held, and what is due to it.
        /// </summary>
        /// <param name="account">The account.</param>
        /// <param name="lines">Its posted lines.</param>
        /// <param name="assets">The tenant's assets.</param>
        /// <param name="symbols">The tenant's symbols.</param>
        /// <param name="closes">Closing prices.</param>
        /// <param name="rates">Interest rates (the risk-free rate).</param>
        /// <returns>The set.</returns>
        public static AccountHistorySet BuildAll(
            AccountFact account,
            IEnumerable<PostedLine> lines,
            IEnumerable<AssetFact> assets,
            IEnumerable<SymbolFact> symbols,
            IEnumerable<ClosingPriceFact> closes,
            IEnumerable<InterestRateFact> rates)
        {
            ArgumentNullException.ThrowIfNull(account);
            var lineList = lines as IReadOnlyCollection<PostedLine> ?? lines.ToArray();
            var assetList = assets as IReadOnlyCollection<AssetFact> ?? assets.ToArray();
            var assetById = assetList.ToDictionary(asset => asset.AssetId);
            var currencies = lineList
                .Where(line => line.AccountId == account.AccountId && line.Effect == LineEffect.Change && assetById.ContainsKey(line.AssetId))
                .Select(line => assetById[line.AssetId].QuoteCurrency)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .ToArray();
            var histories = currencies.Select(currency => Build(account, lineList, assetList, symbols, closes, rates, currency)).ToArray();
            return new AccountHistorySet(account.AccountId, histories);
        }

        public static AccountStatistics Statistics(Guid accountId, IReadOnlyList<AccountDay> days, IEnumerable<string> gaps)
        {
            ArgumentNullException.ThrowIfNull(days);
            var measured = days.Where(day => day.Return is not null).ToArray();
            var figures = Performance.Measure(
                measured.Select(day => (double)day.Return!.Value).ToArray(),
                measured.Select(day => (double)(day.RiskFreeReturn ?? 0m)).ToArray());
            return new AccountStatistics(
                accountId,
                days.Count > 0 ? days[0].Date : null,
                days.Count > 0 ? days[^1].Date : null,
                days.Count > 0 ? days[^1].Value : null,
                days.Sum(day => day.Flow),
                figures.Returns,
                figures.TotalReturn,
                figures.AnnualizedReturn,
                figures.Volatility,
                figures.SharpeRatio,
                figures.MaximumDrawdown,
                figures.Returns >= ReturnsToRank && figures.SharpeRatio is not null,
                gaps.ToArray());
        }

        private static Guid? CashOf(string currency, IEnumerable<AssetFact> assets, IEnumerable<SymbolFact> symbols)
        {
            var currencies = symbols.Where(symbol => symbol.Scheme == SymbolScheme.Currency && symbol.Code == currency).Select(symbol => symbol.NodeId).ToHashSet();
            return assets.Where(asset => asset.AssetType == AssetType.Cash && currencies.Contains(asset.AssetId)).Select(asset => (Guid?)asset.AssetId).FirstOrDefault();
        }

        private static decimal? LastOnOrBefore(SortedList<DateOnly, decimal> list, DateOnly day)
        {
            var keys = list.Keys;
            int low = 0, high = keys.Count - 1, found = -1;
            while (low <= high)
            {
                var middle = (low + high) / 2;
                if (keys[middle] <= day)
                {
                    found = middle;
                    low = middle + 1;
                }
                else
                {
                    high = middle - 1;
                }
            }

            return found >= 0 ? list.Values[found] : null;
        }

        private static decimal? Round(decimal? value, int places) => value is { } number ? Math.Round(number, places, MidpointRounding.ToEven) : null;
    }
}
