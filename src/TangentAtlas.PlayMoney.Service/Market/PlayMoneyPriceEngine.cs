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
        private readonly MadeUpPrices madeUp = new(
            options.Seed is { } seed ? new Random(seed) : new Random(),
            bookOptions.MarketClose - bookOptions.SimulatedOpen,
            options.DefaultDailyVolatility);

        private DateOnly? loaded;
        private DateOnly? closed;

        /// <summary>Does what the time of day calls for: load, move prices, or settle the day.</summary>
        /// <param name="cancellationToken">Cancels the work.</param>
        /// <returns>A task that completes when it is done.</returns>
        public async Task TickAsync(CancellationToken cancellationToken)
        {
            var today = book.Today;
            if (!book.IsTradingDay(today))
            {
                return;
            }

            var time = book.TimeOfDay;
            if (this.loaded != today && time >= options.LoadTime && time < bookOptions.MarketClose)
            {
                this.loaded = today;
                await this.LoadAsync(cancellationToken);
            }

            if (book.PricesMove)
            {
                if (options.Mode == PlayMoneyPriceMode.Live && feed is not null)
                {
                    var watched = book.WatchedSecurities(clock.GetUtcNow() - options.WatchWindow).Order(StringComparer.Ordinal).ToList();
                    foreach (var batch in watched.Chunk(Math.Max(1, options.LiveBatchSize)))
                    {
                        book.SetPrices(await feed.GetLiveAsync(batch, cancellationToken), BrokerQuoteKind.Delayed);
                    }
                }
                else
                {
                    book.SetPrices(this.madeUp.Step(book.LastPrices(), options.TickInterval), BrokerQuoteKind.Simulated);
                }
            }
            else if (this.closed != today && time >= bookOptions.MarketClose)
            {
                this.closed = today;
                book.CloseTheDay();
                LogClosed(logger, today);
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

        [LoggerMessage(Level = LogLevel.Information, Message = "Closed {Day}.")]
        private static partial void LogClosed(ILogger logger, DateOnly day);

        [LoggerMessage(Level = LogLevel.Warning, Message = "A tick failed; prices stay where they are.")]
        private static partial void LogTickFailed(ILogger logger, Exception exception);

        [LoggerMessage(Level = LogLevel.Warning, Message = "No morning load: EODHD_API_TOKEN or the database is not set.  Prices move from the last closes kept.")]
        private static partial void LogNoFeed(ILogger logger);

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
            }
        }
    }
}
