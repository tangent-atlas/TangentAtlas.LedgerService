// <copyright file="InMemoryMarketHistoryStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The store in memory, for the in-memory ledger and the tests: kept for the life of the process, so a restart fetches
    /// again (as the ledger did before history was stored).
    /// </summary>
    public sealed class InMemoryMarketHistoryStore : IMarketHistoryStore
    {
        private readonly Lock gate = new();
        private readonly Dictionary<(MarketSeriesKind, string), SeriesCoverage> coverage = new();
        private readonly Dictionary<(MarketSeriesKind, string), SortedDictionary<DateOnly, object>> rows = new();

        /// <summary>Gets how many saves have been made (for tests).</summary>
        public int Saves { get; private set; }

        /// <inheritdoc/>
        public Task<SeriesCoverage?> GetCoverageAsync(MarketSeriesKind kind, string code, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                return Task.FromResult(this.coverage.TryGetValue((kind, Key(code)), out var found) ? found : null);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<DailyClose>> ReadClosesAsync(string ticker, DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyClose>>(this.Read<DailyClose>(MarketSeriesKind.Closes, ticker, from).Where(close => close.Date <= through).ToArray());

        /// <inheritdoc/>
        public Task<IReadOnlyList<CashDividend>> ReadDividendsAsync(string ticker, DateOnly from, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CashDividend>>(this.Read<CashDividend>(MarketSeriesKind.Dividends, ticker, from));

        /// <inheritdoc/>
        public Task<IReadOnlyList<StockSplit>> ReadSplitsAsync(string ticker, DateOnly from, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<StockSplit>>(this.Read<StockSplit>(MarketSeriesKind.Splits, ticker, from));

        /// <inheritdoc/>
        public Task<IReadOnlyList<DailyRate>> ReadRatesAsync(string code, DateOnly from, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DailyRate>>(this.Read<DailyRate>(MarketSeriesKind.Rates, code, from));

        /// <inheritdoc/>
        public Task SaveAsync(MarketSeriesKind kind, string code, MarketRows rows, SeriesCoverage coverage, (DateOnly From, DateOnly Through)? replace, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(rows);
            lock (this.gate)
            {
                var key = (kind, Key(code));
                if (!this.rows.TryGetValue(key, out var series))
                {
                    series = new SortedDictionary<DateOnly, object>();
                    this.rows[key] = series;
                }

                var items = MarketRowDates.Of(rows).ToArray();
                if (replace is { } range)
                {
                    var kept = items.Select(item => item.Date).ToHashSet();
                    foreach (var date in series.Keys.Where(date => date >= range.From && date <= range.Through && !kept.Contains(date)).ToArray())
                    {
                        series.Remove(date);
                    }
                }

                foreach (var (date, item) in items)
                {
                    series[date] = item;
                }

                this.coverage[key] = coverage;
                this.Saves++;
            }

            return Task.CompletedTask;
        }

        private static string Key(string code) => code.ToUpperInvariant();

        private T[] Read<T>(MarketSeriesKind kind, string code, DateOnly from)
        {
            lock (this.gate)
            {
                return this.rows.TryGetValue((kind, Key(code)), out var series)
                    ? series.Where(pair => pair.Key >= from).Select(pair => (T)pair.Value).ToArray()
                    : [];
            }
        }
    }
}
