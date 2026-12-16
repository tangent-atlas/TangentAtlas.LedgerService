// <copyright file="PlayMoneyPriceEngine.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using TangentAtlas.Brokers;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service.Storage;

    /// <summary>
    /// The Brokerage's day: the morning load on a trading day, prices moving from the simulated open to the close (made up, or
    /// live from EODHD), and at the close the day settled: market-on-close orders filled at the last price, other day orders
    /// expired.  Everything it changes is saved before the next tick.
    /// </summary>
    /// <param name="book">The books.</param>
    /// <param name="persistence">Saves what changed.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">How prices are got.</param>
    /// <param name="bookOptions">The Brokerage's day.</param>
    /// <param name="loader">The morning load, or null with no EODHD token or no database.</param>
    /// <param name="feed">EODHD, or null with no token.</param>
    /// <param name="history">The closes kept, or null with no database.</param>
    /// <param name="logger">The log.</param>
    public sealed partial class PlayMoneyPriceEngine(
        PlayMoneyBook book,
        PlayMoneyPersistence persistence,
        TimeProvider clock,
        PlayMoneyMarketOptions options,
        PlayMoneyOptions bookOptions,
        PlayMoneyMarketLoader? loader,
        EodhdFeed? feed,
        IPlayMoneyHistory? history,
        ILogger<PlayMoneyPriceEngine> logger) : BackgroundService
    {
        /// <summary>The exchanges' trading day, 9:30 to 4:00, over which a security's real daily volume trades.</summary>
        private static readonly TimeSpan ExchangeSession = TimeSpan.FromHours(6.5);

        /// <summary>How long a failed morning load waits before it is tried again.</summary>
        private static readonly TimeSpan LoadRetry = TimeSpan.FromMinutes(1);

        /// <summary>How often the day's real closes are asked for until EODHD publishes them, some hours after the close.</summary>
        private static readonly TimeSpan CloseRetry = TimeSpan.FromMinutes(5);

        private readonly MadeUpPrices madeUp = new(
            options.Seed is { } seed ? new Random(seed) : new Random(),
            bookOptions.MarketClose - bookOptions.SimulatedOpen,
            options.DefaultDailyVolatility,
            options.DefaultTradesPerSecond);

        private DateTimeOffset? nextLiveAt;
        private DateOnly? loaded;
        private DateTimeOffset? retryLoadAt;
        private DateOnly? closed;
        private DateTimeOffset? retryCloseAt;
        private DateOnly? closesThrough;
        private bool closesThroughRead;

        /// <summary>Does what the time of day calls for: load, move prices, or settle the day.</summary>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>A task that completes when it is done.</returns>
        public async Task TickAsync(CancellationToken cancellationToken)
        {
            var today = book.Today;
            await this.SettleAsync(today, cancellationToken);
            if (!book.IsTradingDay(today))
            {
                await persistence.FlushAsync(cancellationToken);
                return;
            }

            var time = book.TimeOfDay;
            if (this.loaded != today && time >= options.LoadTime && time < bookOptions.MarketClose && !(clock.GetUtcNow() < this.retryLoadAt))
            {
                try
                {
                    await this.LoadAsync(cancellationToken);
                    this.closesThroughRead = false;   // the load kept the closes it was missing: read again how far they go
                    this.loaded = today;
                    this.retryLoadAt = null;
                }
                catch (Exception exception) when (exception is not OperationCanceledException and not InvalidOperationException)
                {
                    // EODHD or the database isn't there yet: prices move from the closes kept, and the load is tried again quietly
                    // a minute on (founder, December 11: nothing waits on another service to start).  Said once, without the trace.
                    if (this.retryLoadAt is null)
                    {
                        LogLoadWaiting(logger, exception.Message);
                    }

                    this.retryLoadAt = clock.GetUtcNow() + LoadRetry;
                }
            }

            if (book.PricesMove)
            {
                if (options.Mode == PlayMoneyPriceMode.Live && feed is not null)
                {
                    // Each security asked for is a call of EODHD's daily allowance: ask only over the order window, and only
                    // as often as the delayed prices move, not on every tick.
                    var now = clock.GetUtcNow();
                    if (time < options.LiveFrom || now < this.nextLiveAt)
                    {
                        await persistence.FlushAsync(cancellationToken);
                        return;
                    }

                    this.nextLiveAt = now + options.LiveInterval;
                    var watched = book.WatchedSecurities(now - options.WatchWindow).Order(StringComparer.Ordinal).ToList();
                    foreach (var batch in watched.Chunk(Math.Max(1, options.LiveBatchSize)))
                    {
                        book.SetPrices(await feed.GetLiveAsync(batch, cancellationToken), BrokerQuoteKind.Delayed);
                    }
                }
                else
                {
                    var now = clock.GetUtcNow();
                    var opened = now - (time - bookOptions.SimulatedOpen);
                    if (this.madeUp.Advance(book.LastPrices(), now, opened) is { Count: > 0 } traded)
                    {
                        book.SetPrices(traded, BrokerQuoteKind.Simulated);
                    }
                }
            }

            await persistence.FlushAsync(cancellationToken);
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(options.TickInterval, clock);
            do
            {
                try
                {
                    await this.TickAsync(stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException and not InvalidOperationException)
                {
                    // A failed feed request leaves the prices where they are; the next tick tries again.
                    LogTickFailed(logger, exception);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "The morning load is waiting ({Reason}); prices move from the closes kept, and it is tried again each minute.")]
        private static partial void LogLoadWaiting(ILogger logger, string reason);

        [LoggerMessage(Level = LogLevel.Information, Message = "Closed {Day}.")]
        private static partial void LogClosed(ILogger logger, DateOnly day);

        [LoggerMessage(Level = LogLevel.Information, Message = "Closed {Day} at its real closes ({Closes} securities).")]
        private static partial void LogClosedAtRealCloses(ILogger logger, DateOnly day, int closes);

        [LoggerMessage(Level = LogLevel.Information, Message = "{Day}'s orders wait for its real closes; asked again every five minutes until EODHD publishes them.")]
        private static partial void LogCloseWaiting(ILogger logger, DateOnly day);

        [LoggerMessage(Level = LogLevel.Warning, Message = "A tick failed; prices stay where they are.")]
        private static partial void LogTickFailed(ILogger logger, Exception exception);

        [LoggerMessage(Level = LogLevel.Warning, Message = "No morning load: EODHD_API_TOKEN or the database is not set.  Prices move from the last closes kept.")]
        private static partial void LogNoFeed(ILogger logger);

        /// <summary>
        /// Closes a day once its close has passed (founder, December 12): market-on-close orders fill at the day's real close,
        /// never at a made-up price, so they wait until EODHD publishes it; and the day's real close becomes each security's
        /// price, so the Brokerage quotes last night's close until the next day's prices move, whether it had orders or not.
        /// The day is the earliest with orders still open from it, else the last market day closed whose closes it doesn't have:
        /// a Brokerage that wasn't running at the close, or restarted since, closes that day when it next runs, at that day's
        /// real closes.  With no feed the made-up last price is the close, as before.
        /// </summary>
        private async Task SettleAsync(DateOnly today, CancellationToken cancellationToken)
        {
            var now = clock.GetUtcNow();
            if (now < this.retryCloseAt)
            {
                return;
            }

            if (feed is null)
            {
                if ((book.UnsettledDay() is not null || this.closed != today) && book.IsTradingDay(today) && book.TimeOfDay >= bookOptions.MarketClose)
                {
                    book.CloseTheDay();
                    this.closed = today;
                    LogClosed(logger, today);
                }

                return;
            }

            if (!this.closesThroughRead)
            {
                this.closesThrough = history is null ? null : await history.GetLastDayAsync(cancellationToken);
                this.closesThroughRead = true;
            }

            var lastClosed = this.LastClosedDay(today);
            if ((book.UnsettledDay() ?? (this.closesThrough < lastClosed || this.closesThrough is null ? lastClosed : null)) is not { } day)
            {
                return;
            }

            var listed = book.LastPrices().Select(price => price.Key).ToHashSet(StringComparer.Ordinal);
            System.Collections.Generic.List<EodhdClose> closes;
            try
            {
                closes = (await feed.GetClosesAsync(day, cancellationToken)).Where(close => close.Day == day && listed.Contains(close.Code)).ToList();
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not InvalidOperationException)
            {
                // EODHD isn't reachable: asked again with the next try, not on every tick.
                closes = [];
            }

            if (closes.Count == 0)
            {
                if (this.retryCloseAt is null)
                {
                    LogCloseWaiting(logger, day);
                }

                this.retryCloseAt = now + CloseRetry;
                return;
            }

            if (history is not null)
            {
                await history.SaveClosesAsync(closes.Select(close => new DailyCloseRow(close.Code, close.Day, close.Close, close.Volume)), cancellationToken);
            }

            book.CloseTheDay(day, closes.ToDictionary(close => close.Code, close => close.Close, StringComparer.Ordinal));
            this.retryCloseAt = null;
            if (!(this.closesThrough >= day))
            {
                this.closesThrough = day;
            }

            if (day == today)
            {
                this.closed = today;
            }

            LogClosedAtRealCloses(logger, day, closes.Count);
        }

        /// <summary>The last market day whose close has passed: today after four, else the market day before.</summary>
        private DateOnly LastClosedDay(DateOnly today)
        {
            var day = book.IsTradingDay(today) && book.TimeOfDay >= bookOptions.MarketClose ? today : today.AddDays(-1);
            while (!book.IsTradingDay(day))
            {
                day = day.AddDays(-1);
            }

            return day;
        }

        private async Task LoadAsync(CancellationToken cancellationToken)
        {
            if (loader is null)
            {
                LogNoFeed(logger);
            }
            else
            {
                await loader.LoadAsync(cancellationToken);
            }

            if (history is not null)
            {
                this.madeUp.SetVolatilities(await history.GetDailyVolatilitiesAsync(book.Today.AddYears(-1), cancellationToken));
                var volumes = await history.GetDollarVolumesAsync(book.Today.AddDays(-options.VolumeDays * 7 / 5), cancellationToken);
                this.madeUp.SetTradeRates(MadeUpPrices.TradeRates(volumes, options.AverageTradeValue, ExchangeSession, options.MaximumTradesPerSecond));
            }
        }
    }
}
