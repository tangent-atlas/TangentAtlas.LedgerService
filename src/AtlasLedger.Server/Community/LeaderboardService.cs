// <copyright file="LeaderboardService.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Scores the published portfolios after each close (founder, December 22, 2026).  This is the only code that takes any
    /// figure across households, and it can't look for a portfolio: it starts from the list of what people have published, and copies
    /// each one's daily returns in Play Money out of the snapshot the rules already made.  It never writes to a household.
    /// </summary>
    /// <remarks>
    /// Which boards are posted is kept with them, so a restart, or a second server, posts nothing twice.  If it stops, the last
    /// board stays up with its date, and the days missed are filled in when it runs again.
    /// </remarks>
    public sealed partial class LeaderboardService : BackgroundService
    {
        private readonly Ledger ledger;

        private readonly HoldingsStore holdings;

        private readonly ICommunityStore store;

        private readonly LeaderboardOptions options;

        private readonly TimeProvider time;

        private readonly ILogger<LeaderboardService> logger;

        private BoardDay? done;

        /// <summary>Initializes a new instance of the <see cref="LeaderboardService"/> class.</summary>
        /// <param name="ledger">The ledger, for who belongs and what is open.</param>
        /// <param name="holdings">The rules' published snapshots.</param>
        /// <param name="store">The entries, and where the boards go.</param>
        /// <param name="options">How often to look.</param>
        /// <param name="time">The clock.</param>
        /// <param name="logger">The log.</param>
        public LeaderboardService(Ledger ledger, HoldingsStore holdings, ICommunityStore store, IOptions<LeaderboardOptions> options, TimeProvider time, ILogger<LeaderboardService> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.ledger = ledger;
            this.holdings = holdings;
            this.store = store;
            this.options = options.Value;
            this.time = time;
            this.logger = logger;
        }

        /// <summary>Posts the board that is due, if it isn't up.</summary>
        /// <param name="cancellationToken">Stops the work.</param>
        /// <returns>True if one was posted.</returns>
        public async Task<bool> PostAsync(CancellationToken cancellationToken)
        {
            var now = this.time.GetUtcNow();
            var due = LeaderboardRules.Due(now);
            if (due == this.done)
            {
                return false;   // without asking the database, so it can pause
            }

            if (await this.store.FindLatestBoardAsync(cancellationToken).ConfigureAwait(false) is { } latest
                && (latest.Date > due.Date || (latest.Date == due.Date && (latest.IsFinal || !due.IsFinal))))
            {
                this.done = due;
                return false;
            }

            var posted = new List<(PublishedEntry Entry, IReadOnlyList<EntryDay> Days)>();
            var ended = new List<PublishedEntry>();
            foreach (var entry in await this.store.ListEntriesAsync(cancellationToken).ConfigureAwait(false))
            {
                if (this.ledger.FindPartition(entry.Entry.TenantId) is not { IsFaulted: false } partition)
                {
                    // A household the ledger doesn't have, or couldn't load, says nothing about who belongs to it: the entry stays as it is.
                    posted.Add((entry, []));
                    continue;
                }

                if (!IsStillTheirs(partition, entry))
                {
                    ended.Add(entry);
                    continue;
                }

                if (this.holdings.Find(entry.Entry.TenantId) is not { } snapshot)
                {
                    this.LogWaiting(due.Date);   // the rules haven't been over it since the server started: try again soon
                    return false;
                }

                var history = snapshot.Portfolios
                    .FirstOrDefault(books => books.PortfolioId == entry.Entry.PortfolioId)?.Books
                    .FirstOrDefault(book => book.Currency == CurrencyCode.PlayMoney);
                posted.Add((entry, LeaderboardRules.DaysThatCount(entry.Entry.PublishedAt, history, due.Date)));
            }

            await this.store.PostBoardAsync(due, posted, ended, now, cancellationToken).ConfigureAwait(false);
            this.done = due;
            this.LogPosted(due.Date, due.IsFinal, posted.Count, ended.Count);
            return true;
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await this.PostAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
#pragma warning disable CA1031 // A failed run is logged and tried again next time; nothing else depends on it.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    this.LogFailed(exception);
                }

                await Task.Delay(this.options.Interval, this.time, stoppingToken).ConfigureAwait(false);
            }
        }

        private static bool IsStillTheirs(LedgerPartition partition, PublishedEntry entry)
        {
            lock (partition.SyncRoot)
            {
                return entry.People.Any(person => partition.FindUserByIdentity(person.Issuer, person.Subject) != null)
                    && partition.FindNode(entry.Entry.PortfolioId) is { NodeType: NodeType.Portfolio, NodeStatus: NodeStatus.Active };
            }
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Leaderboard: posted for {Date} (final: {IsFinal}): {Count} entries, {Ended} taken down.")]
        private partial void LogPosted(DateOnly date, bool isFinal, int count, int ended);

        [LoggerMessage(Level = LogLevel.Information, Message = "Leaderboard: the board for {Date} waits for the rules to run in every household with an entry.")]
        private partial void LogWaiting(DateOnly date);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Leaderboard: the board couldn't be posted; it is tried again at the next interval.")]
        private partial void LogFailed(Exception exception);
    }
}
