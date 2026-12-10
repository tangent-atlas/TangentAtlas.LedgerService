// <copyright file="RankingBook.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Jobs;
    using AtlasLedger.Server.Market;
    using AtlasLedger.Server.Ranking;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;

    /// <summary>
    /// The rankings in force, for every tenant's rules: the latest ranking whose rebalance has closed, each company with its
    /// market value carried from the ranking's close to the rebalance's by its total return (the published rule).  Rankings
    /// and market history are public and licensed to Tangent Atlas: read once per server, shared by every tenant, never
    /// persisted by the ledger.  An index with no ranking has no companies here, and its portfolios hold no targets.
    /// </summary>
    public sealed partial class RankingBook : BackgroundService
    {
        /// <summary>The indexes the book follows.</summary>
        public static readonly IReadOnlyList<string> Indexes = [MarketRankingsController.TA500];

        /// <summary>How often the book looks for a new ranking or the rebalance's closes.</summary>
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromMinutes(30);

        private readonly IRankingStore rankings;

        private readonly IMarketHistoryStore history;

        private readonly RulesWakeups wakeups;

        private readonly TimeProvider time;

        private readonly ILogger<RankingBook> logger;

        private readonly SemaphoreSlim refreshed = new SemaphoreSlim(1, 1);

        private readonly Dictionary<string, (DateOnly RankingDay, bool IsComplete)> built = new Dictionary<string, (DateOnly, bool)>(StringComparer.Ordinal);

        private IReadOnlyList<RankedCompanyFact> companies = [];

        /// <summary>Initializes a new instance of the <see cref="RankingBook"/> class.</summary>
        /// <param name="rankings">The rankings.</param>
        /// <param name="history">The market history.</param>
        /// <param name="wakeups">Wakes the tenants' rules when the book changes.</param>
        /// <param name="time">The clock.</param>
        /// <param name="logger">The log.</param>
        public RankingBook(IRankingStore rankings, IMarketHistoryStore history, RulesWakeups wakeups, TimeProvider time, ILogger<RankingBook> logger)
        {
            this.rankings = rankings;
            this.history = history;
            this.wakeups = wakeups;
            this.time = time;
            this.logger = logger;
        }

        /// <summary>Gets the companies of every ranking in force; a new list each time it changes.</summary>
        public IReadOnlyList<RankedCompanyFact> Companies => Volatile.Read(ref this.companies);

        /// <summary>The rebalance day of a ranking: the Friday after the ranking day (the third Friday of its month).</summary>
        /// <param name="rankingDay">The ranking day.</param>
        /// <returns>The rebalance day.</returns>
        public static DateOnly RebalanceDayOf(DateOnly rankingDay) => rankingDay.AddDays(7);

        /// <summary>Reads the rankings again, and the market history the rebalance values need, when anything is new.</summary>
        /// <param name="cancellationToken">Stops reading.</param>
        /// <returns>True when the companies changed.</returns>
        public async Task<bool> RefreshAsync(CancellationToken cancellationToken)
        {
            await this.refreshed.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var now = this.time.GetUtcNow();
                var changed = false;
                var next = new List<RankedCompanyFact>();
                foreach (var indexCode in Indexes)
                {
                    var stored = await this.rankings.ReadAsync(indexCode, cancellationToken).ConfigureAwait(false);
                    var inForce = stored
                        .Where(ranking => MarketCalendar.CloseTime(RebalanceDayOf(ranking.RankingDay)) <= now)
                        .MaxBy(ranking => ranking.RankingDay);
                    var current = this.Companies.Where(company => company.IndexCode == indexCode).ToArray();
                    if (inForce is null)
                    {
                        changed |= current.Length > 0;
                        this.built.Remove(indexCode);
                        continue;
                    }

                    if (this.built.TryGetValue(indexCode, out var was) && was.RankingDay == inForce.RankingDay && was.IsComplete)
                    {
                        next.AddRange(current);
                        continue;
                    }

                    var (valued, isComplete) = await this.ValueAsync(indexCode, inForce, cancellationToken).ConfigureAwait(false);
                    this.built[indexCode] = (inForce.RankingDay, isComplete);
                    changed |= !valued.SequenceEqual(current);
                    next.AddRange(valued);
                }

                if (changed)
                {
                    Volatile.Write(ref this.companies, next.ToArray());
                    this.LogChanged(next.Count);
                }

                return changed;
            }
            finally
            {
                this.refreshed.Release();
            }
        }

        /// <inheritdoc/>
        public override void Dispose()
        {
            this.refreshed.Dispose();
            base.Dispose();
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (await this.RefreshAsync(stoppingToken).ConfigureAwait(false))
                    {
                        this.wakeups.WakeAll();
                    }

                    await Task.Delay(RefreshInterval, this.time, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
#pragma warning disable CA1031 // A failed read is logged and tried again at the next refresh; the rules keep what they had.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    this.LogFailed(exception);
                    await Task.Delay(RefreshInterval, this.time, stoppingToken).ConfigureAwait(false);
                }
            }
        }

        private async Task<(IReadOnlyList<RankedCompanyFact> Companies, bool IsComplete)> ValueAsync(string indexCode, StoredRanking ranking, CancellationToken cancellationToken)
        {
            var rebalance = RebalanceDayOf(ranking.RankingDay);
            var isComplete = true;
            var companies = new List<RankedCompanyFact>(ranking.Companies.Count);
            foreach (var entry in ranking.Companies.OrderBy(entry => entry.Rank))
            {
                var closes = await this.history.ReadClosesAsync(entry.Code, ranking.TradingDay, rebalance, cancellationToken).ConfigureAwait(false);
                var dividends = await this.history.ReadDividendsAsync(entry.Code, ranking.TradingDay, cancellationToken).ConfigureAwait(false);
                var splits = await this.history.ReadSplitsAsync(entry.Code, ranking.TradingDay, cancellationToken).ConfigureAwait(false);
                isComplete &= closes.Any(close => close.Date == rebalance);
                var returns = new TickerHistory(
                    entry.Code,
                    closes.ToDictionary(close => close.Date, close => close.Close),
                    dividends.Where(dividend => dividend.ExDate <= rebalance).GroupBy(dividend => dividend.ExDate).ToDictionary(group => group.Key, group => group.Sum(dividend => dividend.Amount)),
                    splits.Where(split => split.Date <= rebalance && split.Ratio > 0m).GroupBy(split => split.Date).ToDictionary(group => group.Key, group => group.Aggregate(1m, (product, split) => product * split.Ratio))).TotalReturns();
                var value = entry.MarketValue * IndexWeights.Growth(returns, ranking.TradingDay, rebalance);
                companies.Add(new RankedCompanyFact(indexCode, ranking.RankingDay, rebalance, entry.Rank, entry.Cik, entry.Code, entry.Name, value));
            }

            return (companies, isComplete);
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Ranking book: {Count} ranked companies in force.")]
        private partial void LogChanged(int count);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Ranking book: the rankings couldn't be read; the rules keep what they had.")]
        private partial void LogFailed(Exception exception);
    }
}
