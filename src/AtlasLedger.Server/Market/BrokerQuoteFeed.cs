// <copyright file="BrokerQuoteFeed.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Brokers;
    using AtlasLedger.Server.Diagnostics;
    using AtlasLedger.Server.Switches;
    using AtlasLedger.Server.Trading;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;
    using TangentAtlas.Brokers;

    /// <summary>
    /// The market as the brokers quote it.  In each tenant with an account at a broker the ledger reaches, every listing in that
    /// broker's settlement currency is priced from the broker's quotes, asked for on every tick.  It runs while its switch
    /// (<see cref="ServiceSwitchboard.MarketFeed"/>) is on.
    /// </summary>
    /// <remarks>
    /// The Play Money Brokerage moves its own prices (real time, or made up from the last real close, labelled as such); the
    /// ledger only reads them.  An asset also held at an institution the ledger has no broker for is priced by the market's
    /// closes instead.  Prices go straight into each tenant's lock-free price store: no transaction, never persisted; a quote
    /// that hasn't changed isn't published again, so a tick costs only what changed.  A broker that stops answering for longer
    /// than <see cref="MarketFeedOptions.UnreachableAfter"/> is an error on each account there, cleared by its next answer
    /// (founder, December 17): prices never flash or say how old they are; only an unhealthy broker is shown.
    /// </remarks>
    internal sealed partial class BrokerQuoteFeed : BackgroundService
    {
        private readonly Ledger ledger;
        private readonly BrokerConnections connections;
        private readonly ServiceSwitch serviceSwitch;
        private readonly MarketFeedOptions options;
        private readonly TimeProvider timeProvider;
        private readonly ILogger<BrokerQuoteFeed> logger;
        private readonly RepeatedProblems problems;
        private readonly BrokerDifferences differences;

        /// <summary>When each broker that isn't answering first failed.</summary>
        private readonly Dictionary<EventSource, DateTimeOffset> failingSince = new();

        /// <summary>The accounts showing each broker's error, to clear when it answers.</summary>
        private readonly Dictionary<EventSource, HashSet<(Guid TenantId, Guid AccountId)>> shown = new();

        /// <summary>Initializes a new instance of the <see cref="BrokerQuoteFeed"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="connections">The brokers.</param>
        /// <param name="differences">Where an unhealthy broker's error is shown, on each account there.</param>
        /// <param name="switchboard">The services' switches.</param>
        /// <param name="options">The settings.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="logger">The log.</param>
        public BrokerQuoteFeed(Ledger ledger, BrokerConnections connections, BrokerDifferences differences, ServiceSwitchboard switchboard, IOptions<MarketFeedOptions> options, TimeProvider timeProvider, ILogger<BrokerQuoteFeed> logger)
        {
            ArgumentNullException.ThrowIfNull(switchboard);
            ArgumentNullException.ThrowIfNull(options);
            this.ledger = ledger;
            this.connections = connections;
            this.differences = differences;
            this.serviceSwitch = switchboard[ServiceSwitchboard.MarketFeed];
            this.options = options.Value;
            this.timeProvider = timeProvider;
            this.logger = logger;
            this.problems = new RepeatedProblems(timeProvider);
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    if (!this.serviceSwitch.IsOn)
                    {
                        // Switched off, the feed asks no broker: it has nothing to say about their health.
                        foreach (var source in this.shown.Keys.ToArray())
                        {
                            this.Answered(source);
                        }

                        await this.serviceSwitch.WaitForChangeAsync(stoppingToken).ConfigureAwait(false);
                        continue;
                    }

                    using var timer = new PeriodicTimer(this.options.TickInterval, this.timeProvider);
                    do
                    {
                        // Prices are never worth stopping the ledger for: a tick that fails is logged once and tried again.
                        try
                        {
                            await this.TickAsync(stoppingToken).ConfigureAwait(false);
                            this.problems.Cleared("tick");
                        }
                        catch (Exception exception) when (exception is not OperationCanceledException)
                        {
                            if (this.problems.ShouldLog("tick"))
                            {
                                this.LogTickFailed(exception);
                            }
                        }
                    }
                    while (this.serviceSwitch.IsOn && await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        /// <summary>Who wants each broker's quotes: by broker, then by security, each tenant and the currency it is listed in.</summary>
        private Dictionary<EventSource, Dictionary<string, List<(LedgerPartition Partition, string Currency)>>> Wanted()
        {
            var wanted = new Dictionary<EventSource, Dictionary<string, List<(LedgerPartition Partition, string Currency)>>>();
            foreach (var partition in this.ledger.Partitions.Where(partition => !partition.IsFaulted).ToArray())
            {
                lock (partition.SyncRoot)
                {
                    var routed = partition.Accounts
                        .Where(account => account.Institution is { } institution && this.connections.Find(institution.Source) is not null)
                        .Select(account => account.Institution!)
                        .DistinctBy(institution => institution.InstitutionId)
                        .ToArray();
                    if (routed.Length == 0)
                    {
                        continue;
                    }

                    var elsewhere = partition.Accounts.Where(account => account.Institution is not { } institution || this.connections.Find(institution.Source) is null).Select(account => account.AccountId).ToHashSet();
                    var heldElsewhere = partition.Positions.Where(position => position.Quantity != 0m && elsewhere.Contains(position.AccountId)).Select(position => position.AssetId).ToHashSet();
                    var quoteCurrencies = partition.Assets.ToDictionary(asset => asset.AssetId, asset => asset.QuoteCurrency);
                    foreach (var institution in routed)
                    {
                        if (partition.FindAsset(institution.SettlementAssetId)?.QuoteCurrency is not { } currency)
                        {
                            continue;
                        }

                        if (!wanted.TryGetValue(institution.Source, out var securities))
                        {
                            wanted[institution.Source] = securities = new Dictionary<string, List<(LedgerPartition, string)>>(StringComparer.Ordinal);
                        }

                        var listed = partition.Symbols.Where(symbol => symbol.Scheme == SymbolScheme.Ticker && quoteCurrencies.GetValueOrDefault(symbol.NodeId) == currency && !heldElsewhere.Contains(symbol.NodeId));
                        foreach (var symbol in listed)
                        {
                            if (!securities.TryGetValue(symbol.Code, out var holders))
                            {
                                securities[symbol.Code] = holders = [];
                            }

                            if (!holders.Contains((partition, currency)))
                            {
                                holders.Add((partition, currency));
                            }
                        }
                    }
                }
            }

            return wanted;
        }

        private async Task TickAsync(CancellationToken cancellationToken)
        {
            foreach (var (source, securities) in this.Wanted())
            {
                // A broker whose households hold nothing it lists (a new account, in cash) has nothing to quote.
                if (securities.Count == 0)
                {
                    continue;
                }

                // Quotes are the same for every customer: one household's sign-in asks for them all.
                var route = this.connections.Find(source)!;
                var tenantId = securities.Values.First()[0].Partition.TenantId;
                BrokerConnection? connection = null;
                try
                {
                    (var broker, connection) = await this.connections.ConnectAsync(route, tenantId, cancellationToken).ConfigureAwait(false);
                    foreach (var batch in securities.Keys.Order(StringComparer.Ordinal).Chunk(Math.Max(1, broker.Limits.MaximumQuotesPerRequest)))
                    {
                        foreach (var quote in await broker.GetQuotesAsync(connection, batch, cancellationToken).ConfigureAwait(false))
                        {
                            if (quote.Last <= 0m || !securities.TryGetValue(quote.SecurityId, out var holders))
                            {
                                continue;
                            }

                            foreach (var (partition, currency) in holders)
                            {
                                // Unchanged, the same quote again; a new day's at the same price is still new (it is today's).
                                if (partition.FindPrice(SymbolScheme.Ticker, quote.SecurityId, currency) is { } price && price.Last == quote.Last && price.AsOf >= quote.Time)
                                {
                                    continue;
                                }

                                partition.PublishPrice(new Price { Scheme = SymbolScheme.Ticker, Code = quote.SecurityId, Currency = currency, Last = quote.Last, AsOf = quote.Time });
                            }
                        }
                    }

                    if (this.problems.Cleared($"quotes:{source}"))
                    {
                        this.LogBrokerBack(source);
                    }

                    this.Answered(source);
                }
                catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.NeedsSignIn && connection is not null)
                {
                    this.connections.Forget(source, tenantId, connection);
                    this.Unanswered(source);
                }
                catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.TryLater)
                {
                    // Not there yet (it starts after the ledger), or busy: asked again next tick, quietly.  The ledger and the
                    // broker don't depend on one another (founder, December 11); only a long wait is shown.
                    this.LogQuotesUnavailable(source, exception.Failure.Reason);
                    this.Unanswered(source);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Prices stay where they were, and are asked for again next tick.  One outage fails every tick, so it is logged once.
                    if (this.problems.ShouldLog($"quotes:{source}"))
                    {
                        this.LogQuotesFailed(exception, source);
                    }

                    this.Unanswered(source);
                }
            }
        }

        /// <summary>A broker answered: it is healthy, and any error it showed goes.</summary>
        private void Answered(EventSource source)
        {
            this.failingSince.Remove(source);
            if (this.shown.Remove(source, out var accounts))
            {
                foreach (var (tenantId, accountId) in accounts)
                {
                    this.differences.Set(tenantId, accountId, BreachRules.BrokerUnreachable, null);
                }
            }
        }

        /// <summary>A broker didn't answer: once it has gone without for long enough, each account there shows an error.</summary>
        private void Unanswered(EventSource source)
        {
            var now = this.timeProvider.GetUtcNow();
            if (!this.failingSince.TryGetValue(source, out var since))
            {
                this.failingSince[source] = since = now;
            }

            if (now - since < this.options.UnreachableAfter)
            {
                return;
            }

            if (!this.shown.TryGetValue(source, out var accounts))
            {
                this.shown[source] = accounts = [];
            }

            foreach (var (tenantId, accountId) in this.AccountsAt(source))
            {
                accounts.Add((tenantId, accountId));
                this.differences.Set(
                    tenantId,
                    accountId,
                    BreachRules.BrokerUnreachable,
                    new Breach(BreachRules.Named(BreachRules.BrokerUnreachable, accountId), accountId, AlertSeverity.Error, "The broker isn't answering: prices aren't updating.", "Prices stay where they were until the broker answers again. This clears by itself when it does."));
            }
        }

        /// <summary>Every open account at a broker, in every household.</summary>
        private List<(Guid TenantId, Guid AccountId)> AccountsAt(EventSource source)
        {
            var accounts = new List<(Guid TenantId, Guid AccountId)>();
            foreach (var partition in this.ledger.Partitions.Where(partition => !partition.IsFaulted).ToArray())
            {
                lock (partition.SyncRoot)
                {
                    accounts.AddRange(partition.Accounts.Where(account => account.Institution?.Source == source).Select(account => (partition.TenantId, account.AccountId)));
                }
            }

            return accounts;
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Quotes from {Broker} failed; prices stay where they were.")]
        private partial void LogQuotesFailed(Exception exception, EventSource broker);

        [LoggerMessage(Level = LogLevel.Error, Message = "The market feed's tick failed; prices stay where they were, and it tries again next tick.")]
        private partial void LogTickFailed(Exception exception);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Quotes from {Broker} aren't available ({Reason}); asked again next tick.")]
        private partial void LogQuotesUnavailable(EventSource broker, string reason);

        [LoggerMessage(Level = LogLevel.Information, Message = "Quotes from {Broker} are back.")]
        private partial void LogBrokerBack(EventSource broker);
    }
}
