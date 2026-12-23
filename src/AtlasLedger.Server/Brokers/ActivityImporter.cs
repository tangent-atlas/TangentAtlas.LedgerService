// <copyright file="ActivityImporter.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Diagnostics;
    using AtlasLedger.Server.Events;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Switches;
    using AtlasLedger.Server.Trading;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;
    using TangentAtlas.Brokers;

    /// <summary>
    /// Brings each account's records at its broker into the log (broker design §8): deposits and withdrawals, shares moved in
    /// and out, dividends, splits, fees, and the customer's own trades.  Each is recorded once, keyed on the broker's
    /// transaction ID.  Once a market day, after the close, it compares the broker's positions and cash with what the log adds up
    /// to; a difference is an alert on the account, never corrected.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A trade from one of our orders is counted from the order's executions, by the router, and not again here.  While one of an
    /// account's orders has been sent and not yet answered, a trade the ledger can't place is left for the next pass: it may be
    /// that order's.
    /// </para>
    /// <para>
    /// One import runs at a time in a household: what a person enters is sent to the broker and brought back in the same turn,
    /// so the event carries the person's request.
    /// </para>
    /// </remarks>
    public sealed partial class ActivityImporter : BackgroundService
    {
        private const string TransactionPrefix = "transaction:";
        private const string OrderPrefix = "order:";
        private readonly Ledger ledger;
        private readonly BrokerConnections connections;
        private readonly BrokerDifferences differences;
        private readonly HoldingsStore holdings;
        private readonly ServiceSwitch serviceSwitch;
        private readonly BrokerOptions options;
        private readonly TimeProvider timeProvider;
        private readonly ILogger<ActivityImporter> logger;
        private readonly RepeatedProblems problems;
        private readonly ConcurrentDictionary<Guid, SemaphoreSlim> turns = new();
        private readonly ConcurrentDictionary<(Guid TenantId, Guid AccountId), DateOnly> caughtUp = new();
        private readonly ConcurrentDictionary<(Guid TenantId, Guid AccountId), DateOnly> compared = new();

        /// <summary>Initializes a new instance of the <see cref="ActivityImporter"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="connections">The brokers.</param>
        /// <param name="differences">Where differences go.</param>
        /// <param name="holdings">What the rules add the log up to.</param>
        /// <param name="switchboard">The services' switches: it runs with the broker's.</param>
        /// <param name="options">The settings.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="logger">The log.</param>
        public ActivityImporter(Ledger ledger, BrokerConnections connections, BrokerDifferences differences, HoldingsStore holdings, ServiceSwitchboard switchboard, IOptions<BrokerOptions> options, TimeProvider timeProvider, ILogger<ActivityImporter> logger)
        {
            ArgumentNullException.ThrowIfNull(switchboard);
            ArgumentNullException.ThrowIfNull(options);
            this.ledger = ledger;
            this.connections = connections;
            this.differences = differences;
            this.holdings = holdings;
            this.serviceSwitch = switchboard[ServiceSwitchboard.Broker];
            this.options = options.Value;
            this.timeProvider = timeProvider;
            this.logger = logger;
            this.problems = new RepeatedProblems(timeProvider);
        }

        /// <summary>Runs work in the household's turn: no import runs alongside it.</summary>
        /// <typeparam name="T">What the work returns.</typeparam>
        /// <param name="tenantId">The household.</param>
        /// <param name="work">The work.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>What the work returned.</returns>
        public async Task<T> InTurnAsync<T>(Guid tenantId, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(work);
            var turn = this.turns.GetOrAdd(tenantId, _ => new SemaphoreSlim(1, 1));
            await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await work(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                turn.Release();
            }
        }

        /// <summary>Brings one account's records in; call it in the household's turn (<see cref="InTurnAsync"/>).</summary>
        /// <param name="partition">The household.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="requests">The broker's transactions that carry out a person's requests, by transaction ID: their events carry the request's ID.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The sequence the records were written at; null when there was nothing new.</returns>
        public async Task<long?> ImportAsync(LedgerPartition partition, Guid accountId, IReadOnlyDictionary<string, Guid>? requests, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(partition);
            if (this.TargetOf(partition, accountId) is not { } target)
            {
                return null;
            }

            var (broker, connection) = await this.connections.ConnectAsync(target.Route, partition.TenantId, cancellationToken).ConfigureAwait(false);
            try
            {
                var now = this.timeProvider.GetUtcNow();
                var today = MarketDay(now);
                var key = (partition.TenantId, accountId);
                var back = this.caughtUp.TryGetValue(key, out var through) ? Math.Min(today.DayNumber - through.DayNumber + broker.Limits.TransactionRevisionDays, broker.Limits.MaximumDateRangeDays - 1) : broker.Limits.MaximumDateRangeDays - 1;
                var transactions = new List<BrokerTransaction>();
                string? pageToken = null;
                do
                {
                    var page = await broker.GetTransactionsAsync(connection, target.Number, new BrokerDateRange(today.AddDays(-back), today), pageToken, cancellationToken).ConfigureAwait(false);
                    transactions.AddRange(page.Items);
                    pageToken = page.NextPageToken;
                }
                while (pageToken is not null);

                var sequence = this.Record(partition, target, transactions, requests ?? new Dictionary<string, Guid>(), now);
                this.caughtUp[key] = today;
                await this.CompareIfDueAsync(partition, target, broker, connection, now, cancellationToken).ConfigureAwait(false);
                return sequence;
            }
            catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.NeedsSignIn)
            {
                this.connections.Forget(target.Route.Source, partition.TenantId, connection);
                throw;
            }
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
                        await this.serviceSwitch.WaitForChangeAsync(stoppingToken).ConfigureAwait(false);
                        continue;
                    }

                    using var timer = new PeriodicTimer(this.options.ImportInterval, this.timeProvider);
                    do
                    {
                        foreach (var partition in this.ledger.Partitions.ToArray())
                        {
                            if (partition.IsFaulted)
                            {
                                continue;
                            }

                            // Never worth stopping the ledger for: the broker keeps its records, and they are read again next pass.
                            try
                            {
                                await this.ImportAllAsync(partition, stoppingToken).ConfigureAwait(false);
                            }
                            catch (Exception exception) when (exception is not OperationCanceledException)
                            {
                                if (this.problems.ShouldLog($"pass:{partition.TenantId}"))
                                {
                                    this.LogPassFailed(exception, partition.TenantId);
                                }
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

        private static DateOnly MarketDay(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime);

        /// <summary>Cash to the cent, which is all two books can agree on: a broker may keep a fraction of one.</summary>
        private static decimal Cents(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

        private static string Shown(decimal value) => value.ToString("#,##0.######", CultureInfo.InvariantCulture);

        /// <summary>The event a broker's transaction is; null, with the security, when it names one the household doesn't know.</summary>
        private static (AccountActivityEvent? Value, string? Unknown) EventOf(LedgerPartition partition, Target target, BrokerTransaction transaction)
        {
            Asset? asset = null;
            if (transaction.SecurityId is { } securityId)
            {
                asset = partition.FindSymbol(SymbolScheme.Ticker, securityId, target.Currency) is { } symbol ? partition.FindAsset(symbol.NodeId) : null;
                if (asset is null)
                {
                    return (null, securityId);
                }
            }

            var cash = target.CashAssetId;
            var amount = transaction.Amount;
            var quantity = transaction.Quantity;
            AccountActivityEvent? value = transaction.Kind switch
            {
                BrokerTransactionKind.Trade when asset is not null => new TradeEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    Items =
                    [
                        new ActivityItem(asset.AssetId, quantity, -amount, quantity != 0m ? Math.Abs(amount / quantity) : null),
                        new ActivityItem(cash, amount, amount),
                    ],
                },
                BrokerTransactionKind.Dividend or BrokerTransactionKind.Interest => new IncomeEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    IncomeType = transaction.Kind == BrokerTransactionKind.Dividend ? IncomeType.Dividend : IncomeType.Interest,
                    PaidByAssetId = asset?.AssetId,
                    Items = [new ActivityItem(cash, amount, amount)],
                },
                BrokerTransactionKind.Deposit or BrokerTransactionKind.Withdrawal => new CashMovementEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    Method = CashMethod.Ach,
                    Items = [new ActivityItem(cash, amount, amount)],
                },
                BrokerTransactionKind.SharesIn or BrokerTransactionKind.SharesOut when asset is not null => new ReceiveAndDeliverEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    Reason = quantity > 0m ? DeliveryReason.TransferIn : DeliveryReason.TransferOut,
                    Items = [Transferred(asset, quantity)],
                },
                BrokerTransactionKind.Split when asset is not null => new ReceiveAndDeliverEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    Reason = DeliveryReason.Split,
                    Items = amount == 0m
                        ? [new ActivityItem(asset.AssetId, quantity, 0m)]
                        : [new ActivityItem(asset.AssetId, quantity, 0m), new ActivityItem(cash, amount, amount)],   // a fraction paid in cash
                },
                BrokerTransactionKind.Fee => new FeeEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    Items = [new ActivityItem(cash, amount, amount, FeeType: FeeType.Other)],
                },
                _ when amount != 0m && asset is null => new CashMovementEvent
                {
                    AccountId = target.AccountId,
                    TradeDate = transaction.TradeDate,
                    SettlementDate = transaction.SettlementDate,
                    Method = CashMethod.Other,
                    Items = [new ActivityItem(cash, amount, amount)],
                },
                _ => null,
            };
            return (value, null);
        }

        /// <summary>Shares moved in kind: a flow, valued at the latest price if there is one.</summary>
        private static ActivityItem Transferred(Asset asset, decimal quantity)
        {
            var price = asset.EffectivePrice?.Price;
            return new ActivityItem(asset.AssetId, quantity, price is { } known ? decimal.Round(quantity * asset.QuantityFactor * known * asset.PriceFactor, 2) : null, price);
        }

        /// <summary>Whether an order for the account has been sent and not yet answered: until it is, its fills could look like the customer's own.</summary>
        private static bool AwaitsAnswer(LedgerPartition partition, Guid accountId)
        {
            var answered = partition.Events.Where(row => row.CausationId is not null).Select(row => row.CausationId!.Value).ToHashSet();
            return partition.Events
                .Where(row => row.EventType == EventType.BrokerOrderSent && !answered.Contains(row.EventId))
                .Select(EventRows.Read)
                .OfType<BrokerOrderSentEvent>()
                .Any(sent => sent.AccountId == accountId);
        }

        private Target? TargetOf(LedgerPartition partition, Guid accountId)
        {
            lock (partition.SyncRoot)
            {
                if (partition.FindAccount(accountId) is { ExternalAccountId: { Length: > 0 } number, Institution: { } institution } account
                    && this.connections.Find(institution.Source) is { } route
                    && partition.FindAsset(institution.SettlementAssetId) is { } cash)
                {
                    return new Target(account.AccountId, route, new BrokerAccountId(number), cash.AssetId, cash.QuoteCurrency);
                }

                return null;
            }
        }

        private async Task ImportAllAsync(LedgerPartition partition, CancellationToken cancellationToken)
        {
            Guid[] accounts;
            lock (partition.SyncRoot)
            {
                accounts = [.. partition.Accounts.Where(account => account.Institution is { } institution && this.connections.Find(institution.Source) is not null && account.ExternalAccountId is { Length: > 0 }).Select(account => account.AccountId)];
            }

            // A source's problem in this tenant is said once (then hourly while it goes on), and its end once, after a pass in
            // which every one of the tenant's accounts there was read: one account that fails beside others that work is still
            // a problem, not one that starts and ends on every pass.
            var failed = new HashSet<EventSource>();
            var read = new HashSet<EventSource>();
            foreach (var accountId in accounts)
            {
                var source = this.TargetOf(partition, accountId)?.Route.Source;
                try
                {
                    await this.InTurnAsync(partition.TenantId, token => this.ImportAsync(partition, accountId, null, token), cancellationToken).ConfigureAwait(false);
                    if (source is { } known)
                    {
                        read.Add(known);
                    }
                }
                catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.TryLater)
                {
                    // Not there yet (it starts after the ledger), or busy: read again next pass, quietly.  The ledger and the broker
                    // don't depend on one another (founder, December 11).
                    this.LogImportUnavailable(source, exception.Failure.Reason);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // Read again next pass: nothing is lost, since the broker keeps its records.  One outage fails every account, so
                    // it is logged once.
                    if (source is { } known)
                    {
                        failed.Add(known);
                    }

                    if (this.problems.ShouldLog(ImportProblem(source, partition.TenantId)))
                    {
                        this.LogImportFailed(exception, source, partition.TenantId);
                    }
                }
            }

            foreach (var source in read.Except(failed))
            {
                if (this.problems.Cleared(ImportProblem(source, partition.TenantId)))
                {
                    this.LogBrokerBack(source, partition.TenantId);
                }
            }

            // The key of a source's import problem in one tenant.
            static string ImportProblem(EventSource? source, Guid tenantId) => $"import:{source}:{tenantId}";
        }

        private long? Record(LedgerPartition partition, Target target, IReadOnlyList<BrokerTransaction> transactions, IReadOnlyDictionary<string, Guid> requests, DateTimeOffset now)
        {
            var source = target.Route.Source;
            lock (partition.SyncRoot)
            {
                var mayBeOurs = AwaitsAnswer(partition, target.AccountId);
                var unknown = new SortedSet<string>(StringComparer.Ordinal);
                var rows = new List<Event>();
                var transactionId = Guid.CreateVersion7(now);
                foreach (var transaction in transactions.OrderBy(item => item.Time).ThenBy(item => item.TransactionId, StringComparer.Ordinal))
                {
                    var sourceId = TransactionPrefix + transaction.TransactionId;
                    if (partition.FindEventByBySource(source, sourceId) is not null)
                    {
                        continue;
                    }

                    // Our own order's trade is counted from its executions; one that might be ours waits for the router.
                    if (transaction.Kind == BrokerTransactionKind.Trade && transaction.OrderId is { } orderId && (mayBeOurs || partition.FindEventByBySource(source, OrderPrefix + orderId) is not null))
                    {
                        continue;
                    }

                    var (value, security) = EventOf(partition, target, transaction);
                    if (security is not null)
                    {
                        unknown.Add(security);
                    }

                    if (value is not null)
                    {
                        var requestId = requests.TryGetValue(transaction.TransactionId, out var request) ? request : transactionId;
                        rows.Add(EventRows.Row(value, OrderRouter.ReportId(source, sourceId), source, sourceId, transaction.Time, enteredTime: now, transactionId: requestId));
                    }
                }

                this.differences.Set(
                    partition.TenantId,
                    target.AccountId,
                    BreachRules.BrokerSecurityUnknown,
                    unknown.Count == 0 ? null : new Breach(BreachRules.Named(BreachRules.BrokerSecurityUnknown, target.AccountId), target.AccountId, AlertSeverity.Warning, "The broker reports a security the household doesn't know yet: its records wait.", string.Join(", ", unknown)));
                if (rows.Count == 0)
                {
                    return null;
                }

                using var write = partition.BeginTransaction();
                foreach (var row in rows)
                {
                    write.InsertEvent(row);
                }

                return write.Commit();
            }
        }

        /// <summary>
        /// Once a market day, after the close and once the rules have added up everything in the log, compares the broker's
        /// positions and cash with the log's.  An account that differed is compared again on every pass, at any hour, so its alert
        /// goes as soon as the two agree rather than at the next market day's comparison.
        /// </summary>
        private async Task CompareIfDueAsync(LedgerPartition partition, Target target, IBroker broker, BrokerConnection connection, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var today = MarketDay(now);
            var key = (partition.TenantId, target.AccountId);
            var isDue = MarketCalendar.IsMarketDay(today) && now >= MarketCalendar.CloseTime(today) + this.options.ComparisonTime && !(this.compared.TryGetValue(key, out var last) && last >= today);
            if (!isDue && !this.differences.Has(partition.TenantId, target.AccountId, BreachRules.BrokerDisagrees))
            {
                return;
            }

            DateTimeOffset newest;
            lock (partition.SyncRoot)
            {
                newest = partition.Events.Select(row => row.EnteredTime).DefaultIfEmpty(DateTimeOffset.MinValue).Max();
            }

            if (this.holdings.Find(partition.TenantId) is not { } snapshot || snapshot.AsOf <= newest)
            {
                return;   // the rules haven't added up the latest records yet: next pass
            }

            var state = await broker.GetAccountStateAsync(connection, target.Number, cancellationToken).ConfigureAwait(false);
            var logged = snapshot.Positions.Where(position => position.AccountId == target.AccountId).GroupBy(position => position.AssetId).ToDictionary(group => group.Key, group => group.Sum(position => position.Quantity));
            var lines = new List<string>();
            lock (partition.SyncRoot)
            {
                var seen = new HashSet<Guid> { target.CashAssetId };
                if (Cents(logged.GetValueOrDefault(target.CashAssetId)) != Cents(state.Cash))
                {
                    lines.Add($"Cash: the broker has {Shown(state.Cash)}, the ledger {Shown(logged.GetValueOrDefault(target.CashAssetId))}.");
                }

                foreach (var position in state.Positions.Where(position => position.Quantity != 0m).OrderBy(position => position.SecurityId, StringComparer.Ordinal))
                {
                    if (partition.FindSymbol(SymbolScheme.Ticker, position.SecurityId, target.Currency) is not { } symbol)
                    {
                        lines.Add($"{position.SecurityId}: the broker has {Shown(position.Quantity)}, a security the household doesn't know.");
                        continue;
                    }

                    seen.Add(symbol.NodeId);
                    if (logged.GetValueOrDefault(symbol.NodeId) != position.Quantity)
                    {
                        lines.Add($"{position.SecurityId}: the broker has {Shown(position.Quantity)}, the ledger {Shown(logged.GetValueOrDefault(symbol.NodeId))}.");
                    }
                }

                foreach (var (assetId, quantity) in logged.Where(pair => !seen.Contains(pair.Key) && pair.Value != 0m))
                {
                    var name = partition.Symbols.FirstOrDefault(symbol => symbol.NodeId == assetId && symbol.Scheme == SymbolScheme.Ticker)?.Code ?? assetId.ToString();
                    lines.Add($"{name}: the broker has none, the ledger {Shown(quantity)}.");
                }
            }

            if (isDue)
            {
                this.compared[key] = today;
            }

            this.differences.Set(
                partition.TenantId,
                target.AccountId,
                BreachRules.BrokerDisagrees,
                lines.Count == 0 ? null : new Breach(BreachRules.Named(BreachRules.BrokerDisagrees, target.AccountId), target.AccountId, AlertSeverity.Error, "The broker's positions or cash differ from the ledger's.", string.Join(" ", lines)));
        }

        [LoggerMessage(Level = LogLevel.Warning, Message = "Imports from {Broker} failed (tenant {TenantId}); they are read again next pass.  Logged again in an hour if it goes on.")]
        private partial void LogImportFailed(Exception exception, EventSource? broker, Guid tenantId);

        [LoggerMessage(Level = LogLevel.Error, Message = "The import pass for tenant {TenantId} failed; it is tried again next pass.")]
        private partial void LogPassFailed(Exception exception, Guid tenantId);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Imports from {Broker} aren't available ({Reason}); read again next pass.")]
        private partial void LogImportUnavailable(EventSource? broker, string reason);

        [LoggerMessage(Level = LogLevel.Information, Message = "Imports from {Broker} are working again (tenant {TenantId}).")]
        private partial void LogBrokerBack(EventSource broker, Guid tenantId);

        private sealed record Target(Guid AccountId, IBrokerRoute Route, BrokerAccountId Number, Guid CashAssetId, string Currency);
    }
}
