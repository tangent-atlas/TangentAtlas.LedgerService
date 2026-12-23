// <copyright file="MarketHistoryService.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Diagnostics;
    using AtlasLedger.Server.Switches;
    using Bellerophon.Rules;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Loads market history into every tenant: for each US ticker it knows, the closes from 45 days before its first event (DaysBeforeFirstEvent),
    /// its dividends and splits, and the risk-free rate (the Treasury's 13-week bill), as ephemeral facts for the rules; then, each market day after the
    /// close, that day's.  History only: a ticker's latest price is its broker's quote, never a close of ours.  The vendor is
    /// asked once per ticker for what no tenant has yet, so a thousand tenants holding the same stocks cost the same calls
    /// as one.  Behind it, the source keeps what it fetches in our database (StoredMarketHistorySource), so a restart
    /// reads the database, and the vendor is asked only for what is new.  A pass runs every refresh interval, and at once when
    /// a tenant is created or something is committed in it (seen after its next rules cycle): a personal index's new
    /// companies can't be weighed until their closes are in (December 14: the holdings took up to a minute to appear).
    /// </summary>
    internal sealed partial class MarketHistoryService : BackgroundService
    {
        private readonly Ledger ledger;

        private readonly IMarketHistorySource source;

        private readonly MarketHistoryOptions options;

        private readonly ServiceSwitch serviceSwitch;

        private readonly TimeProvider timeProvider;

        private readonly ILogger<MarketHistoryService> logger;

        /// <summary>A source or a pass that keeps failing is logged once, then once an hour, not for every ticker on every pass.</summary>
        private readonly RepeatedProblems problems;

        private readonly ConcurrentDictionary<string, Series<DailyClose>> closes = new ConcurrentDictionary<string, Series<DailyClose>>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, Series<CashDividend>> dividends = new ConcurrentDictionary<string, Series<CashDividend>>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, Series<StockSplit>> splits = new ConcurrentDictionary<string, Series<StockSplit>>(StringComparer.OrdinalIgnoreCase);

        private readonly ConcurrentDictionary<string, Series<DailyRate>> rates = new ConcurrentDictionary<string, Series<DailyRate>>(StringComparer.OrdinalIgnoreCase);

        private readonly RulesEngineHost rules;

        /// <summary>Released to run a pass now; never counts past one, so a burst of writes is one pass.</summary>
        private readonly SemaphoreSlim wake = new SemaphoreSlim(0, 1);

        /// <summary>Each tenant's committed sequence at its last rules cycle: a pass runs when it moves.</summary>
        private readonly ConcurrentDictionary<Guid, long> committed = new ConcurrentDictionary<Guid, long>();

        /// <summary>Whether a series failed to load in the pass under way.</summary>
        private bool loadFailed;

        public MarketHistoryService(Ledger ledger, RulesEngineHost rules, IMarketHistorySource source, IOptions<MarketHistoryOptions> options, ServiceSwitchboard switchboard, TimeProvider timeProvider, ILogger<MarketHistoryService> logger)
        {
            this.ledger = ledger;
            this.rules = rules;
            this.source = source;
            this.options = options.Value;
            this.serviceSwitch = switchboard[ServiceSwitchboard.MarketHistory];
            this.timeProvider = timeProvider;
            this.problems = new RepeatedProblems(timeProvider);
            this.logger = logger;
        }

        public override void Dispose()
        {
            this.wake.Dispose();
            base.Dispose();
        }

        /// <summary>
        /// Loads what every tenant is missing, now.
        /// </summary>
        /// <param name="cancellationToken">Cancels the pass.</param>
        /// <returns>A task that completes when the pass is done.</returns>
        public async Task RefreshAsync(CancellationToken cancellationToken)
        {
            this.loadFailed = false;
            var now = this.timeProvider.GetUtcNow();
            var latest = MarketCalendar.LatestClosedDay(now, this.options.ClosesPublishedAfter);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime);
            var needs = new List<(LedgerPartition Partition, DateOnly From, IReadOnlyList<(string Ticker, string Currency)> Tickers)>();
            foreach (var partition in this.ledger.Partitions)
            {
                if (partition.IsFaulted)
                {
                    continue;
                }

                needs.Add(Needs(partition, today, this.options.DaysBeforeFirstEvent));
            }

            if (needs.Count == 0)
            {
                return;
            }

            var from = needs.Min(need => need.From);
            await this.LoadAsync(this.rates, MarketHistoryOptions.RiskFreeRate, from, today, () => this.source.GetRatesAsync(MarketHistoryOptions.RiskFreeRate, from, cancellationToken)).ConfigureAwait(false);
            foreach (var ticker in needs.SelectMany(need => need.Tickers.Select(item => item.Ticker)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var tickerFrom = needs.Where(need => need.Tickers.Any(item => string.Equals(item.Ticker, ticker, StringComparison.OrdinalIgnoreCase))).Min(need => need.From);
                await this.LoadClosesAsync(ticker, tickerFrom, latest, now, cancellationToken).ConfigureAwait(false);
                await this.LoadAsync(this.dividends, ticker, tickerFrom, today, () => this.source.GetDividendsAsync(ticker, tickerFrom, cancellationToken)).ConfigureAwait(false);
                await this.LoadAsync(this.splits, ticker, tickerFrom, today, () => this.source.GetSplitsAsync(ticker, tickerFrom, cancellationToken)).ConfigureAwait(false);
            }

            var published = 0;
            foreach (var (partition, tenantFrom, tickers) in needs)
            {
                published += this.Publish(partition, tenantFrom, tickers);
            }

            if (published > 0)
            {
                this.LogPublished(published, needs.Count, from, latest);
            }

            if (!this.loadFailed && this.problems.Cleared("load"))
            {
                this.LogLoadsSucceed();
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            this.ledger.PartitionCreated += this.OnPartitionCreated;
            this.rules.CycleCompleted += this.OnCycleCompleted;
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    if (!this.serviceSwitch.IsOn)
                    {
                        await this.serviceSwitch.WaitForChangeAsync(stoppingToken).ConfigureAwait(false);
                        continue;
                    }

                    try
                    {
                        await this.RefreshAsync(stoppingToken).ConfigureAwait(false);
                        if (this.problems.Cleared("pass"))
                        {
                            this.LogPassesSucceed();
                        }
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        if (this.problems.ShouldLog("pass"))
                        {
                            this.LogPassFailed(exception);
                        }
                    }

                    using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    await Task.WhenAny(
                        this.serviceSwitch.WaitForChangeAsync(linked.Token),
                        this.wake.WaitAsync(linked.Token),
                        Task.Delay(this.options.RefreshInterval, this.timeProvider, linked.Token)).ConfigureAwait(false);
                    await linked.CancelAsync().ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                this.ledger.PartitionCreated -= this.OnPartitionCreated;
                this.rules.CycleCompleted -= this.OnCycleCompleted;
            }
        }

        /// <summary>
        /// What a tenant needs: its US tickers (of assets that aren't cash; a Play Money listing needs its dollar listing's
        /// history, which the Play Money broker mirrors) and the day its history starts.
        /// </summary>
        private static (LedgerPartition Partition, DateOnly From, IReadOnlyList<(string Ticker, string Currency)> Tickers) Needs(LedgerPartition partition, DateOnly today, int daysBefore)
        {
            lock (partition.SyncRoot)
            {
                var first = partition.Events.Select(row => (DateTimeOffset?)row.EffectiveTime).Min();
                var from = (first is { } time ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time, MarketCalendar.Zone).DateTime) : today).AddDays(-daysBefore);
                var tickers = partition.Symbols
                    .Where(symbol => symbol.Scheme == SymbolScheme.Ticker)
                    .Select(symbol => (symbol.Code, Asset: partition.FindAsset(symbol.NodeId)))
                    .Where(item => item.Asset is { AssetType: not AssetType.Cash })
                    .Select(item => (item.Code, Currency: PlayMoneyMarket.MirroredCurrency(item.Asset!.QuoteCurrency) ?? item.Asset!.QuoteCurrency))
                    .Where(item => item.Currency == CurrencyCode.UnitedStatesDollar)
                    .Distinct()
                    .ToArray();
                return (partition, from, tickers);
            }
        }

        private static T[] Items<T>(ConcurrentDictionary<string, Series<T>> cache, string key)
        {
            if (!cache.TryGetValue(key, out var series))
            {
                return [];
            }

            lock (series)
            {
                return series.Items.ToArray();
            }
        }

        private async Task LoadClosesAsync(string ticker, DateOnly from, DateOnly latest, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var series = this.closes.GetOrAdd(ticker, _ => new Series<DailyClose>());
            DateOnly fetchFrom;
            lock (series)
            {
                if (series.From is { } cachedFrom && cachedFrom <= from)
                {
                    // Already from far enough back: only the days since, with the days just before again for corrections, and
                    // not more often than the refresh interval.
                    if (series.Through >= latest || now - series.LastAttempt < this.options.RefreshInterval)
                    {
                        return;
                    }

                    var recent = series.Through!.Value.AddDays(-StoredMarketHistorySource.RecentCloseDays);
                    fetchFrom = recent > from ? recent : from;
                }
                else
                {
                    fetchFrom = from;
                }

                series.LastAttempt = now;
            }

            try
            {
                var fetched = await this.source.GetClosesAsync(ticker, fetchFrom, latest, cancellationToken).ConfigureAwait(false);
                lock (series)
                {
                    var byDate = series.Items.ToDictionary(item => item.Date);
                    foreach (var close in fetched)
                    {
                        byDate[close.Date] = close;
                    }

                    series.Items = byDate.Values.OrderBy(item => item.Date).ToList();
                    series.From = series.From is { } earlier && earlier < fetchFrom ? earlier : fetchFrom;

                    // Through the last day the vendor has: a day it hasn't published yet is asked for again later.
                    series.Through = fetched.Count > 0 ? fetched[^1].Date : series.Through ?? fetchFrom.AddDays(-1);
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                this.loadFailed = true;
                if (this.problems.ShouldLog("load"))
                {
                    this.LogLoadFailed(ticker, "closes", exception.Message);
                }
            }
        }

        /// <summary>
        /// Loads a series that is fetched whole from a day (dividends, splits, rates): once a day, or again when a tenant
        /// needs it from further back.
        /// </summary>
        private async Task LoadAsync<T>(ConcurrentDictionary<string, Series<T>> cache, string key, DateOnly from, DateOnly today, Func<Task<IReadOnlyList<T>>> fetch)
        {
            var series = cache.GetOrAdd(key, _ => new Series<T>());
            lock (series)
            {
                if (series.From is { } cachedFrom && cachedFrom <= from && series.Through >= today)
                {
                    return;
                }
            }

            try
            {
                var fetched = await fetch().ConfigureAwait(false);
                lock (series)
                {
                    series.Items = fetched.ToList();
                    series.From = from;
                    series.Through = today;
                }
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or System.Text.Json.JsonException or TaskCanceledException)
            {
                this.loadFailed = true;
                if (this.problems.ShouldLog("load"))
                {
                    this.LogLoadFailed(key, typeof(T).Name, exception.Message);
                }
            }
        }

        /// <summary>
        /// Publishes to a tenant what it is missing from the cache.  Publishing a value it already has would wake its rules for
        /// nothing, so only new ones are.
        /// </summary>
        private int Publish(LedgerPartition partition, DateOnly from, IReadOnlyList<(string Ticker, string Currency)> tickers)
        {
            var now = this.timeProvider.GetUtcNow();
            var count = 0;
            foreach (var rate in Items(this.rates, MarketHistoryOptions.RiskFreeRate).Where(rate => rate.Date >= from))
            {
                if (partition.FindInterestRate(MarketHistoryOptions.RiskFreeRate, rate.Date) is not { } existing || existing.Rate != rate.Rate)
                {
                    count++;
                    partition.PublishInterestRate(new InterestRate { Code = MarketHistoryOptions.RiskFreeRate, Date = rate.Date, Rate = rate.Rate, AsOf = now });
                }
            }

            foreach (var (ticker, currency) in tickers)
            {
                // History only: the latest price is the broker's (founder, December 12), never a close of ours.
                foreach (var close in Items(this.closes, ticker).Where(close => close.Date >= from))
                {
                    if (partition.FindClosingPrice(SymbolScheme.Ticker, ticker, currency, close.Date) is not { } existing || existing.Close != close.Close || PlayMoneyPrices.IsMirrorMissing(partition, SymbolScheme.Ticker, ticker, currency, close.Date))
                    {
                        count++;
                        PlayMoneyPrices.Publish(partition, new ClosingPrice { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = currency, Date = close.Date, Close = close.Close, AsOf = MarketCalendar.CloseTime(close.Date) });
                    }
                }

                foreach (var dividend in Items(this.dividends, ticker).Where(dividend => dividend.ExDate >= from))
                {
                    if (partition.FindDividend(SymbolScheme.Ticker, ticker, dividend.ExDate) is not { } existing || existing.Amount != dividend.Amount || existing.PaymentDate != dividend.PaymentDate)
                    {
                        count++;
                        partition.PublishDividend(new Dividend { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = dividend.Currency, ExDate = dividend.ExDate, PaymentDate = dividend.PaymentDate, Amount = dividend.Amount, AsOf = now });
                    }
                }

                foreach (var split in Items(this.splits, ticker).Where(split => split.Date >= from))
                {
                    if (partition.FindSplit(SymbolScheme.Ticker, ticker, split.Date) is not { } existing || existing.Ratio != split.Ratio)
                    {
                        count++;
                        partition.PublishSplit(new Split { Scheme = SymbolScheme.Ticker, Code = ticker, Date = split.Date, Ratio = split.Ratio, AsOf = now });
                    }
                }
            }

            return count;
        }

        private void OnPartitionCreated(object? sender, LedgerPartition partition) => this.Wake();

        /// <summary>
        /// After a tenant's rules cycle: if anything was committed since the last one (by the rules or through the API), a
        /// pass now, which loads only tickers it hasn't got.  A price tick commits nothing, so it runs no pass.
        /// </summary>
        private void OnCycleCompleted(object? sender, RulesCycleEventArgs eventArgs)
        {
            var tenantId = eventArgs.Result.TenantId;
            if (this.ledger.FindPartition(tenantId) is not { } partition)
            {
                return;
            }

            var sequence = partition.CommittedSequence;
            if (this.committed.TryGetValue(tenantId, out var seen) && seen == sequence)
            {
                return;
            }

            this.committed[tenantId] = sequence;
            this.Wake();
        }

        private void Wake()
        {
            try
            {
                this.wake.Release();
            }
            catch (SemaphoreFullException)
            {
                // A pass is already due.
            }
            catch (ObjectDisposedException)
            {
                // Stopping.
            }
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Market history: published {Count} new value(s) to {Tenants} tenant(s), from {From} through the close of {Latest}.")]
        private partial void LogPublished(int count, int tenants, DateOnly from, DateOnly latest);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Market history: loading failed (first {What} for {Key}: {Reason}); tried again each pass. Logged again in an hour if it goes on.")]
        private partial void LogLoadFailed(string key, string what, string reason);

        [LoggerMessage(Level = LogLevel.Information, Message = "Market history: every series loads again.")]
        private partial void LogLoadsSucceed();

        [LoggerMessage(Level = LogLevel.Error, Message = "Market history: a pass failed; tried again on the next. Logged again in an hour if it goes on.")]
        private partial void LogPassFailed(Exception exception);

        [LoggerMessage(Level = LogLevel.Information, Message = "Market history: passes succeed again.")]
        private partial void LogPassesSucceed();

        private sealed class Series<T>
        {
            public List<T> Items { get; set; } = new List<T>();

            public DateOnly? From { get; set; }

            public DateOnly? Through { get; set; }

            public DateTimeOffset LastAttempt { get; set; }
        }
    }
}
