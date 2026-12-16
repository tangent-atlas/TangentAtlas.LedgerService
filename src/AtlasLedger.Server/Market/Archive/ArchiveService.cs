// <copyright file="ArchiveService.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Keeps the market archive up on the market-archive switch (market-archive-design.md §5): each pass fetches the symbol
    /// lists once a day and the bulk files of every market day within the gap window that has none kept (the days since the
    /// last pass, and any the server missed), and once a week fetches the last days again for corrections.  Each day's
    /// calls are held to a budget.  The backfill is not here: it is <c>tools\Fill-Archive.ps1</c>, run by hand.
    /// </summary>
    public sealed partial class ArchiveService : BackgroundService
    {
        private readonly IMarketArchive archive;

        private readonly IArchiveFeed feed;

        private readonly MarketArchiveOptions options;

        private readonly MarketHistoryOptions marketOptions;

        private readonly TimeProvider clock;

        private readonly ILogger<ArchiveService> logger;

        private DateOnly budgetDay;

        private int spentToday;

        private DateOnly listedOn;

        private DateTimeOffset? refreshedAt;

        /// <summary>
        /// Initializes a new instance of the <see cref="ArchiveService"/> class.
        /// </summary>
        /// <param name="archive">The archive.</param>
        /// <param name="feed">The vendor.</param>
        /// <param name="options">The service's settings.</param>
        /// <param name="marketOptions">The market history's settings (when the day's closes are published).</param>
        /// <param name="clock">The clock.</param>
        /// <param name="logger">The log.</param>
        public ArchiveService(IMarketArchive archive, IArchiveFeed feed, IOptions<MarketArchiveOptions> options, IOptions<MarketHistoryOptions> marketOptions, TimeProvider clock, ILogger<ArchiveService> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(marketOptions);
            this.archive = archive;
            this.feed = feed;
            this.options = options.Value;
            this.marketOptions = marketOptions.Value;
            this.clock = clock;
            this.logger = logger;
        }

        /// <summary>One pass: what is missing is fetched, within the day's budget.</summary>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>The calls the pass spent.</returns>
        public async Task<int> PassAsync(CancellationToken cancellationToken)
        {
            var now = this.clock.GetUtcNow();
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            if (today != this.budgetDay)
            {
                this.budgetDay = today;
                this.spentToday = 0;
            }

            var through = MarketCalendar.LatestClosedDay(now, this.marketOptions.ClosesPublishedAfter);
            var writer = new ArchiveWriter(this.archive, this.feed, new CallBudget(Math.Max(0, this.options.DailyCallBudget - this.spentToday)), this.clock);
            try
            {
                if (this.listedOn != today)
                {
                    await writer.FillListingsAsync(cancellationToken).ConfigureAwait(false);
                    this.listedOn = today;
                }

                var progress = await writer.FillDaysAsync(through.AddDays(-this.options.GapDays), through, false, cancellationToken).ConfigureAwait(false);
                if (progress.Done > 0)
                {
                    this.LogFilled(progress.Done, progress.Left);
                }

                if (this.refreshedAt is null || now - this.refreshedAt >= this.options.RefreshInterval)
                {
                    var refresher = new ArchiveWriter(this.archive, this.feed, new CallBudget(this.options.RefreshCallBudget), this.clock);
                    await refresher.FillDaysAsync(through.AddDays(-this.options.RefreshDays), through, true, cancellationToken).ConfigureAwait(false);
                    this.refreshedAt = now;
                    this.LogRefreshed(refresher.Budget.Spent);
                }
            }
            finally
            {
                this.spentToday += writer.Budget.Spent;
            }

            return writer.Budget.Spent;
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(this.options.CheckInterval);
            do
            {
                try
                {
                    await this.PassAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException or Microsoft.Data.SqlClient.SqlException)
                {
                    this.LogFailed(exception);   // asked again at the next pass
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Market archive: {Days} days filled, {Left} left for the next pass.")]
        private partial void LogFilled(int days, int left);

        [LoggerMessage(Level = LogLevel.Information, Message = "Market archive: the last days fetched again for corrections, {Calls} calls.")]
        private partial void LogRefreshed(int calls);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Market archive: a pass failed; it will be asked again.")]
        private partial void LogFailed(Exception exception);
    }
}
