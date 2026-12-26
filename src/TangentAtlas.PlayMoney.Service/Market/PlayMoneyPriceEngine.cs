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
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service.Storage;

    /// <summary>
    /// The Brokerage's day: the morning load on a trading day, the delayed prices read once a minute from 9:46 to 4:15, and at
    /// 5:00 the day settled at its official closes.  Everything it changes is saved before the next tick.
    /// </summary>
    /// <param name="book">The books.</param>
    /// <param name="persistence">Saves what changed.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">How prices are got.</param>
    /// <param name="loader">The morning load, or null with no EODHD token or no database.</param>
    /// <param name="feed">EODHD, or null with no token.</param>
    /// <param name="history">The closes kept, or null with no database.</param>
    /// <param name="logger">The log.</param>
    public sealed partial class PlayMoneyPriceEngine(
        PlayMoneyBook book,
        PlayMoneyPersistence persistence,
        TimeProvider clock,
        PlayMoneyMarketOptions options,
        PlayMoneyMarketLoader? loader,
        EodhdFeed? feed,
        IPlayMoneyHistory? history,
        ILogger<PlayMoneyPriceEngine> logger) : BackgroundService
    {
        /// <summary>How long a failed morning load waits before it is tried again.</summary>
        private static readonly TimeSpan LoadRetry = TimeSpan.FromMinutes(1);

        /// <summary>How often the day's official closes are asked for until EODHD publishes them.</summary>
        private static readonly TimeSpan CloseRetry = TimeSpan.FromMinutes(5);

        /// <summary>How often they are asked for once the day is past: each request is 100 calls of the day's allowance.</summary>
        private static readonly TimeSpan LateCloseRetry = TimeSpan.FromMinutes(30);

        private DateTimeOffset? readMinute;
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

            // The day's splits and dividends belong to the shares held at the last close, so its orders are settled (or expired, at
            // the open) before the load applies them.
            var isSettled = book.UnsettledDay() is not { } unsettled || unsettled == today;
            if (isSettled && this.loaded != today && time >= options.LoadTime && !book.HasEnded(today) && !(clock.GetUtcNow() < this.retryLoadAt))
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
                    // EODHD or the database isn't there yet: prices stay at the closes kept, and the load is tried again quietly
                    // a minute on (founder, December 11: nothing waits on another service to start).  Said once, without the trace.
                    if (this.retryLoadAt is null)
                    {
                        LogLoadWaiting(logger, exception.Message);
                    }

                    this.retryLoadAt = clock.GetUtcNow() + LoadRetry;
                }
            }

            if (options.ReadDelayedPrices && feed is not null && book.PricesMove)
            {
                var now = clock.GetUtcNow();
                var minute = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerMinute), now.Offset);
                if (minute != this.readMinute)
                {
                    // Once a minute, whether it answers or not: every request is 100 calls of the day's allowance.  The prices
                    // keep the market's own time, so a feed that has stopped shows as old prices, not as current ones.
                    this.readMinute = minute;
                    var delayed = await feed.GetDelayedPricesAsync(cancellationToken);
                    if (delayed.AsOf is { } asOf)
                    {
                        book.SetPrices(delayed.Prices, asOf < now ? asOf : now);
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

        [LoggerMessage(Level = LogLevel.Information, Message = "The morning load is waiting ({Reason}); prices start from the closes kept, and it is tried again each minute.")]
        private static partial void LogLoadWaiting(ILogger logger, string reason);

        [LoggerMessage(Level = LogLevel.Information, Message = "Closed {Day}.")]
        private static partial void LogClosed(ILogger logger, DateOnly day);

        [LoggerMessage(Level = LogLevel.Information, Message = "Closed {Day} at its official closes ({Closes} securities).")]
        private static partial void LogClosedAtRealCloses(ILogger logger, DateOnly day, int closes);

        [LoggerMessage(Level = LogLevel.Information, Message = "{Day}'s orders wait for its official closes; asked again every five minutes, then every half hour after midnight, until EODHD publishes them or the next market day opens.")]
        private static partial void LogCloseWaiting(ILogger logger, DateOnly day);

        [LoggerMessage(Level = LogLevel.Warning, Message = "A tick failed; prices stay where they are.")]
        private static partial void LogTickFailed(ILogger logger, Exception exception);

        [LoggerMessage(Level = LogLevel.Warning, Message = "No morning load: EODHD_API_TOKEN or the database is not set.  Prices stay at the last closes kept.")]
        private static partial void LogNoFeed(ILogger logger);

        /// <summary>
        /// Closes a day once its prices have stopped (founder, December 12 and 16): orders fill at the day's official close, never
        /// at a delayed price, so they wait until EODHD publishes it; and it becomes each security's price, so the Brokerage
        /// quotes last night's close until the next day's prices move, whether it had orders or not.  The closes aren't asked
        /// for before then: EODHD can publish them while orders are still taken, and nobody may trade on a close already known.
        /// The day is the earliest with orders still open from it, else the last market day closed whose closes it doesn't have:
        /// a Brokerage that wasn't running at the close, or restarted since, closes that day when it next runs, at that day's
        /// official closes.  With no feed the last price kept is the close.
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
                if ((book.UnsettledDay() is not null || this.closed != today) && book.IsTradingDay(today) && book.IsSettling(today))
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
            var retry = day == today ? CloseRetry : LateCloseRetry;
            var isAnswered = true;
            System.Collections.Generic.List<EodhdClose> closes;
            try
            {
                closes = (await feed.GetClosesAsync(day, cancellationToken)).Where(close => close.Day == day && listed.Contains(close.Code)).ToList();
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not InvalidOperationException)
            {
                // EODHD isn't reachable: asked again with the next try, not on every tick.
                closes = [];
                isAnswered = false;
            }

            if (closes.Count == 0)
            {
                if (this.retryCloseAt is null)
                {
                    LogCloseWaiting(logger, day);
                }

                if (isAnswered && book.IsCloseOverdue(day))
                {
                    book.CloseTheDay(day, new System.Collections.Generic.Dictionary<string, decimal>());   // its orders expire
                }

                this.retryCloseAt = now + retry;
                return;
            }

            if (history is not null)
            {
                await history.SaveClosesAsync(closes.Select(close => new DailyCloseRow(close.Code, close.Day, close.Close, close.Volume)), cancellationToken);
            }

            book.CloseTheDay(day, closes.ToDictionary(close => close.Code, close => close.Close, StringComparer.Ordinal));

            // An order whose security isn't among the closes yet is asked about again, not filled at another price.
            this.retryCloseAt = book.UnsettledDay() == day ? now + retry : null;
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

        /// <summary>The last market day that may be settled: today from its settlement time, else the market day before.</summary>
        private DateOnly LastClosedDay(DateOnly today)
        {
            var day = book.IsTradingDay(today) && book.IsSettling(today) ? today : today.AddDays(-1);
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
        }
    }
}
