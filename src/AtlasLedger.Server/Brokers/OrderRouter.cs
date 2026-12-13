// <copyright file="OrderRouter.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Diagnostics;
    using AtlasLedger.Server.Events;
    using AtlasLedger.Server.Orders;
    using AtlasLedger.Server.Switches;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;
    using TangentAtlas.Brokers;

    /// <summary>
    /// Sends broker orders to their brokers and records what the brokers say, while its switch
    /// (<see cref="ServiceSwitchboard.Broker"/>) is on.  Nothing is sent while it is off.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each pass, for each account with broker orders still open: it waits until they are durable (nothing leaves the system
    /// before then), reads the account's orders at the broker, and for each of ours:
    /// </para>
    /// <list type="bullet">
    /// <item>if the broker has it (the ID it gave when it took the order), records its fills and how it ended, and cancels it if
    /// a cancel was asked for;</item>
    /// <item>if we have no ID for it, looks for it first: an answer may have been lost after the broker took it.  A broker that
    /// keeps our order ID is asked by that; one that doesn't is matched on the security, side, quantity and type of an order
    /// entered since ours was sent, that no other order of ours has claimed (<c>broker-design.md</c> §7);</item>
    /// <item>if it isn't there, previews it, and places the approved preview.  The run's committed settings are the approval: a
    /// preview the broker refuses is a rejection.</item>
    /// </list>
    /// <para>
    /// Answers are recorded idempotently on the broker's own IDs, so recording one twice records it once.  The rules do the
    /// rest: they book fills to the accounts and work out every order's state.
    /// </para>
    /// </remarks>
    internal sealed partial class OrderRouter : BackgroundService
    {
        private const string AcceptedPrefix = "order:";
        private readonly Ledger ledger;
        private readonly BrokerConnections connections;
        private readonly ServiceSwitch serviceSwitch;
        private readonly BrokerOptions options;
        private readonly TimeProvider timeProvider;
        private readonly ILogger<OrderRouter> logger;

        /// <summary>A broker that keeps failing is logged once, then once an hour, not for every order on every pass.</summary>
        private readonly RepeatedProblems problems;
        private readonly HashSet<EventSource> unknownBrokers = [];

        // Events never change, so each is read once.
        private readonly ConcurrentDictionary<(Guid TenantId, Guid EventId), LedgerEvent> decoded = new();

        /// <summary>Initializes a new instance of the <see cref="OrderRouter"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="connections">The brokers, and each household's sign-in at each.</param>
        /// <param name="switchboard">The services' switches.</param>
        /// <param name="options">The settings.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="logger">The log.</param>
        public OrderRouter(Ledger ledger, BrokerConnections connections, ServiceSwitchboard switchboard, IOptions<BrokerOptions> options, TimeProvider timeProvider, ILogger<OrderRouter> logger)
        {
            this.ledger = ledger;
            this.connections = connections;
            this.serviceSwitch = switchboard[ServiceSwitchboard.Broker];
            this.options = options.Value;
            this.timeProvider = timeProvider;
            this.logger = logger;
            this.problems = new RepeatedProblems(timeProvider);
        }

        /// <summary>
        /// The key an answer is recorded under: the same broker and answer always give the same key (a name-based UUID, version
        /// 8, SHA-256).
        /// </summary>
        /// <param name="source">The broker.</param>
        /// <param name="sourceId">The ID of the answer.</param>
        /// <returns>The key.</returns>
        public static Guid ReportId(EventSource source, string sourceId) => NameBased($"tangent-atlas/broker-answer/{source}/{sourceId}");

        /// <summary>
        /// Our ID for a broker order at the broker: the same on every attempt, and different in each household (households share
        /// nothing, so two may use the same keys).
        /// </summary>
        /// <param name="tenantId">The household.</param>
        /// <param name="brokerOrderId">The broker order.</param>
        /// <returns>The ID.</returns>
        public static string ClientOrderIdFor(Guid tenantId, Guid brokerOrderId) =>
            NameBased($"tangent-atlas/client-order/{tenantId:N}/{brokerOrderId:N}").ToString("N");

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

                    this.LogSwitchedOn(this.connections.Count);
                    using var timer = new PeriodicTimer(this.options.PollInterval, this.timeProvider);
                    do
                    {
                        foreach (var partition in this.ledger.Partitions.ToArray())
                        {
                            if (!partition.IsFaulted)
                            {
                                await this.RouteAsync(partition, stoppingToken).ConfigureAwait(false);
                            }
                        }
                    }
                    while (this.serviceSwitch.IsOn && await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
                    this.LogSwitchedOff();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private static Guid NameBased(string name)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(name));
            hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }

        /// <summary>Whether an order is one of a one-cancels-other group in which another order has filled (any of it).</summary>
        private static bool OneCancelsOther(OrderPlacedEvent order, IReadOnlyDictionary<Guid, OrderPlacedEvent> orders, IReadOnlyDictionary<Guid, OrderState> states)
        {
            var group = new HashSet<Guid>();
            if (order.Link is { Type: OrderLinkType.OneCancelsOther } link)
            {
                group.UnionWith(link.OrderIds);
            }

            foreach (var other in orders.Values.Where(other => other.Link is { Type: OrderLinkType.OneCancelsOther } otherLink && otherLink.OrderIds.Contains(order.OrderId)))
            {
                group.Add(other.OrderId);
                group.UnionWith(other.Link!.OrderIds);
            }

            group.Remove(order.OrderId);
            return group.Any(id => states.GetValueOrDefault(id)?.Legs.Any(leg => leg.Filled > 0m) == true);
        }

        private static BrokerOrderType TypeOf(OrderType type) => type switch
        {
            OrderType.MarketOnClose => BrokerOrderType.MarketOnClose,
            OrderType.Limit => BrokerOrderType.Limit,
            _ => BrokerOrderType.Market,
        };

        private static bool IsOpen(TangentAtlas.Brokers.BrokerOrderStatus status) => status is TangentAtlas.Brokers.BrokerOrderStatus.Accepted or TangentAtlas.Brokers.BrokerOrderStatus.Working or TangentAtlas.Brokers.BrokerOrderStatus.PartlyFilled or TangentAtlas.Brokers.BrokerOrderStatus.CancelRequested;

        /// <summary>What the broker's record of an order says that we may not have recorded yet.</summary>
        private static IEnumerable<BrokerAnswer> AnswersOf(BrokerOrder order, DateTimeOffset now)
        {
            foreach (var execution in order.Executions)
            {
                yield return new BrokerAnswer($"execution:{execution.ExecutionId}", ExecutionReportType.Fill, execution.Quantity, execution.Price, execution.Time, null);
            }

            var ended = order.Executions.Count > 0 ? order.Executions.Max(execution => execution.Time) : now;
            var type = order.Status switch
            {
                TangentAtlas.Brokers.BrokerOrderStatus.Cancelled => ExecutionReportType.Cancelled,
                TangentAtlas.Brokers.BrokerOrderStatus.Rejected => ExecutionReportType.Rejected,
                TangentAtlas.Brokers.BrokerOrderStatus.Expired => ExecutionReportType.Expired,
                _ => (ExecutionReportType?)null,
            };
            if (type is { } finished)
            {
                yield return new BrokerAnswer($"{order.Status}:{order.OrderId}", finished, null, null, ended, order.Reason);
            }
        }

        /// <summary>The broker's order that is ours, found without our ID for it: the earliest unclaimed one like it since ours was sent.</summary>
        private static BrokerOrder? Find(IReadOnlyList<BrokerOrder> orders, Work work, string clientOrderId, bool keepsOurId, HashSet<string> claimed) =>
            orders
                .Where(order => !claimed.Contains(order.OrderId))
                .Where(order => keepsOurId
                    ? order.ClientOrderId == clientOrderId
                    : order.SecurityId == work.Ticker && order.Side == work.Side && order.Quantity == work.Quantity && order.Type == TypeOf(work.OrderType) && order.EnteredAt >= work.SentAt - TimeSpan.FromMinutes(1))
                .OrderBy(order => order.EnteredAt)
                .FirstOrDefault();

        private async Task RouteAsync(LedgerPartition partition, CancellationToken cancellationToken)
        {
            var (works, claimed) = this.OpenOrders(partition);
            foreach (var group in works.GroupBy(work => (work.Broker, work.AccountNumber)))
            {
                if (this.connections.Find(group.Key.Broker) is not { } route)
                {
                    if (this.unknownBrokers.Add(group.Key.Broker))
                    {
                        this.LogNoBroker(group.Key.Broker);
                    }

                    continue;
                }

                BrokerConnection? connection = null;
                try
                {
                    await partition.WaitUntilDurableAsync(group.Max(work => work.Sequence), cancellationToken).ConfigureAwait(false);
                    (var broker, connection) = await this.connections.ConnectAsync(route, partition.TenantId, cancellationToken).ConfigureAwait(false);
                    var account = new BrokerAccountId(group.Key.AccountNumber);
                    var orders = await this.OrdersAsync(broker, connection, account, group.Min(work => work.SentAt), cancellationToken).ConfigureAwait(false);
                    foreach (var work in group)
                    {
                        await this.RouteAsync(partition, broker, connection, account, orders, work, claimed, cancellationToken).ConfigureAwait(false);
                    }

                    if (this.problems.Cleared($"broker:{route.Source}"))
                    {
                        this.LogBrokerBack(route.Source);
                    }
                }
                catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.NeedsSignIn)
                {
                    // Signed out (a token expires, or the broker restarted): sign in again next pass.
                    if (connection is not null)
                    {
                        this.connections.Forget(route.Source, partition.TenantId, connection);
                    }
                }
                catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.TryLater)
                {
                    // Not there yet (it starts after the ledger), or busy: asked again next pass, quietly.  The ledger and the broker
                    // don't depend on one another (founder, December 11); a broker down through a run says so in its alerts.
                    this.LogBrokerUnavailable(route.Source, exception.Failure.Reason);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // The broker didn't answer, or answered badly: ask again next pass.  Nothing is lost, since the broker's account
                    // of the orders is read again every time.  One outage fails every account, so it is logged once.
                    if (this.problems.ShouldLog($"broker:{route.Source}"))
                    {
                        this.LogBrokerFailed(exception, route.Source, partition.TenantId);
                    }
                }
            }
        }

        private async Task RouteAsync(LedgerPartition partition, IBroker broker, BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerOrder> orders, Work work, HashSet<string> claimed, CancellationToken cancellationToken)
        {
            var clientOrderId = ClientOrderIdFor(partition.TenantId, work.BrokerOrderId);
            var brokerOrder = work.BrokerOrderIdAtBroker is { } known
                ? orders.FirstOrDefault(order => order.OrderId == known)
                : Find(orders, work, clientOrderId, broker.Limits.KeepsClientOrderId, claimed);
            if (brokerOrder is not null && work.BrokerOrderIdAtBroker is null)
            {
                // The broker took it, and the answer that said so was lost: record it now, and never send it again.
                claimed.Add(brokerOrder.OrderId);
                this.Record(partition, work, [new BrokerAnswer(AcceptedPrefix + brokerOrder.OrderId, ExecutionReportType.Accepted, null, null, brokerOrder.EnteredAt, null)]);
            }

            if (brokerOrder is null)
            {
                if (work.BrokerOrderIdAtBroker is null && work.IsPending && !work.IsCancelRequested)
                {
                    await this.SendAsync(partition, broker, connection, account, work, clientOrderId, claimed, cancellationToken).ConfigureAwait(false);
                }

                return;
            }

            if (work.IsCancelRequested && IsOpen(brokerOrder.Status))
            {
                var cancellation = await broker.CancelAsync(connection, account, brokerOrder.OrderId, cancellationToken).ConfigureAwait(false);
                brokerOrder = brokerOrder with { Status = cancellation.Status, Reason = cancellation.Reason ?? brokerOrder.Reason };
            }

            this.Record(partition, work, [.. AnswersOf(brokerOrder, this.timeProvider.GetUtcNow())]);
        }

        private async Task SendAsync(LedgerPartition partition, IBroker broker, BrokerConnection connection, BrokerAccountId account, Work work, string clientOrderId, HashSet<string> claimed, CancellationToken cancellationToken)
        {
            var now = this.timeProvider.GetUtcNow();
            var type = TypeOf(work.OrderType);
            if (!broker.Limits.OrderTypes.Contains(type))
            {
                this.Record(partition, work, [new BrokerAnswer($"refused:{clientOrderId}", ExecutionReportType.Rejected, null, null, now, $"The broker doesn't take {work.OrderType} orders.")]);
                return;
            }

            var duration = work.TimeInForce == TimeInForce.GoodTillCancelled ? BrokerDuration.GoodUntilCancelled : BrokerDuration.Day;
            var request = new BrokerOrderRequest(clientOrderId, work.Ticker, work.Side, work.Quantity, type, duration, work.LimitPrice, work.StopPrice);
            var preview = (await broker.PreviewAsync(connection, account, [request], cancellationToken).ConfigureAwait(false)).Single();
            if (!preview.IsAccepted)
            {
                this.Record(partition, work, [new BrokerAnswer($"refused:{clientOrderId}", ExecutionReportType.Rejected, null, null, now, string.Join(" ", preview.Refusals))]);
                return;
            }

            var placement = (await broker.PlaceAsync(connection, account, [preview], cancellationToken).ConfigureAwait(false)).Single();
            if (placement.IsPlaced)
            {
                claimed.Add(placement.OrderId!);
                this.Record(partition, work, [new BrokerAnswer(AcceptedPrefix + placement.OrderId, ExecutionReportType.Accepted, null, null, this.timeProvider.GetUtcNow(), null)]);
                if (this.logger.IsEnabled(LogLevel.Debug))
                {
                    this.LogSent(partition.TenantId, work.BrokerOrderId, work.Side, work.Quantity, work.Ticker);
                }
            }
            else if (placement.Failure is { Kind: BrokerFailureKind.Refused } refusal)
            {
                this.Record(partition, work, [new BrokerAnswer($"refused:{clientOrderId}", ExecutionReportType.Rejected, null, null, now, refusal.Reason)]);
            }
            else if (placement.Failure is { } failure)
            {
                // Try later, sign in, or unknown: nothing is recorded, and next pass looks for the order before sending it again.
                throw new BrokerException(failure);
            }
        }

        /// <summary>The account's orders at the broker, from the day the earliest open order was sent to today, every page.</summary>
        private async Task<IReadOnlyList<BrokerOrder>> OrdersAsync(IBroker broker, BrokerConnection connection, BrokerAccountId account, DateTimeOffset since, CancellationToken cancellationToken)
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(broker.Limits.MarketTimeZone);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(this.timeProvider.GetUtcNow(), zone).DateTime);
            var from = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(since, zone).DateTime);
            if (today.DayNumber - from.DayNumber + 1 > broker.Limits.MaximumDateRangeDays)
            {
                from = today.AddDays(1 - broker.Limits.MaximumDateRangeDays);
            }

            var orders = new List<BrokerOrder>();
            string? pageToken = null;
            do
            {
                var page = await broker.GetOrdersAsync(connection, account, new BrokerDateRange(from <= today ? from : today, today), pageToken, cancellationToken).ConfigureAwait(false);
                orders.AddRange(page.Items);
                pageToken = page.NextPageToken;
            }
            while (pageToken is not null);
            return orders;
        }

        /// <summary>
        /// The tenant's broker orders that need the broker this pass, from its events, and the broker's IDs our orders already
        /// claim.  Besides the ones still open:
        /// <list type="bullet">
        /// <item>a broker order of a replaced order, or of one whose cancel was asked for, is cancelled;</item>
        /// <item>one-cancels-other: once any of the linked orders has a fill, the others are cancelled;</item>
        /// <item>one-triggers-other: the triggered orders are held (not sent) until the trigger has filled, and refused if the
        /// trigger finishes without filling.</item>
        /// </list>
        /// A broker order that can't be routed (no ticker, more than one leg, no institution, no account identifier) is refused
        /// here, as a rejection of our own, rather than tried every pass.
        /// </summary>
        private (List<Work> Works, HashSet<string> Claimed) OpenOrders(LedgerPartition partition)
        {
            var work = new List<Work>();
            var claimed = new HashSet<string>(StringComparer.Ordinal);
            var refused = new List<(BrokerOrderSentEvent Sent, string Text)>();
            lock (partition.SyncRoot)
            {
                var events = partition.Events.Select(row => this.Read(partition.TenantId, row)).OfType<OrderEvent>().ToArray();
                foreach (var accepted in events.OfType<OrderAcceptedEvent>())
                {
                    if (accepted.Envelope.SourceId is { } sourceId && sourceId.StartsWith(AcceptedPrefix, StringComparison.Ordinal))
                    {
                        claimed.Add(sourceId[AcceptedPrefix.Length..]);
                    }
                }

                var orders = events.OfType<OrderPlacedEvent>().ToDictionary(order => order.OrderId);
                var byOrder = events.Where(item => item is not OrderPlacedEvent).ToLookup(item => item.OrderId);
                var replacements = events.OfType<OrderReplacedEvent>().GroupBy(item => item.Replaces).ToDictionary(group => group.Key, group => group.OrderBy(OrderBook.ProcessingOrder).First());
                var states = orders.Values.ToDictionary(order => order.OrderId, order => OrderBook.State(order, byOrder[order.OrderId], replacements.GetValueOrDefault(order.OrderId)));
                var triggers = orders.Values
                    .Where(order => order.Link?.Type == OrderLinkType.OneTriggersOther)
                    .SelectMany(order => order.Link!.OrderIds.Select(child => (Child: child, Trigger: order.OrderId)))
                    .ToLookup(item => item.Child, item => item.Trigger);
                var tickers = partition.Symbols.Where(symbol => symbol.Scheme == SymbolScheme.Ticker).GroupBy(symbol => symbol.NodeId).ToDictionary(group => group.Key, group => group.First().Code);
                foreach (var sent in events.OfType<BrokerOrderSentEvent>())
                {
                    var state = states[sent.OrderId];
                    var brokerState = state.BrokerOrders.First(item => item.BrokerOrderId == sent.BrokerOrderId);
                    if (!brokerState.IsOpen)
                    {
                        continue;
                    }

                    var order = orders[sent.OrderId];
                    var answers = byOrder[sent.OrderId].OfType<BrokerAnswerEvent>().Where(answer => answer.BrokerOrderId == sent.BrokerOrderId).ToArray();
                    var cancels = byOrder[sent.OrderId].OfType<CancelRequestedEvent>().Where(cancel => cancel.BrokerOrderId is null || cancel.BrokerOrderId == sent.BrokerOrderId).ToArray();

                    // Linked orders: a held child waits; a child whose trigger finished without filling is refused.
                    var isHeld = false;
                    foreach (var triggerId in triggers[order.OrderId])
                    {
                        var trigger = states.GetValueOrDefault(triggerId);
                        if (trigger is null || trigger.Status == OrderStatus.Filled)
                        {
                            continue;
                        }

                        if (trigger.IsFinished)
                        {
                            refused.Add((sent, $"The order that was to trigger it ({triggerId}) finished without filling."));
                        }

                        isHeld = true;
                    }

                    if (isHeld)
                    {
                        continue;
                    }

                    var isCancelled = cancels.Length > 0
                        || state.Status == OrderStatus.Replaced
                        || OneCancelsOther(order, orders, states);

                    // The broker is the institution's; the account at the broker is the account's own identifier there.
                    var account = partition.FindAccount(sent.AccountId)!;
                    var institution = account.InstitutionId is { } institutionId ? partition.FindInstitution(institutionId) : null;
                    string? problem = sent.Legs.Count != 1 ? "A broker order is for one security." : null;
                    var brokerLeg = sent.Legs.Count > 0 ? sent.Legs[0] : null;
                    var leg = brokerLeg is null ? null : order.Legs.FirstOrDefault(item => item.LegId == brokerLeg.LegId);
                    string? ticker = null;
                    problem ??= leg is not null && tickers.TryGetValue(leg.AssetId, out ticker) ? null : "The asset has no ticker to trade it by.";
                    problem ??= institution is null ? "The account isn't held at an institution, so there is no broker to send it to." : account.ExternalAccountId is null ? $"The account has no identifier at {institution.Name}." : null;
                    if (problem is not null)
                    {
                        if (answers.Length == 0)
                        {
                            refused.Add((sent, problem));
                        }

                        continue;
                    }

                    var atBroker = answers.OfType<OrderAcceptedEvent>()
                        .Select(accepted => accepted.Envelope.SourceId)
                        .FirstOrDefault(sourceId => sourceId.StartsWith(AcceptedPrefix, StringComparison.Ordinal))?[AcceptedPrefix.Length..];
                    work.Add(new Work(
                        sent.BrokerOrderId,
                        sent.OrderId,
                        institution!.Source,
                        account.ExternalAccountId!,
                        ticker!,
                        OrderBook.SideOf(leg!.Instruction) == OrderSide.Buy ? BrokerSide.Buy : BrokerSide.Sell,
                        brokerLeg!.Quantity,
                        sent.OrderType,
                        sent.LimitPrice,
                        sent.StopPrice,
                        sent.TimeInForce,
                        sent.Envelope.EnteredTime,
                        new[] { sent.Envelope.Sequence }.Concat(cancels.Select(cancel => cancel.Envelope.Sequence)).Concat(replacements.TryGetValue(order.OrderId, out var replacement) ? [replacement.Envelope.Sequence] : []).Max(),
                        answers.Length == 0,
                        isCancelled,
                        atBroker,
                        answers.Select(answer => (answer.Envelope.Source, answer.Envelope.SourceId)).ToHashSet()));
                }
            }

            if (refused.Count > 0)
            {
                var now = this.timeProvider.GetUtcNow();
                var transactionId = Guid.CreateVersion7(now);
                using var transaction = partition.BeginTransaction();
                foreach (var (sent, text) in refused.DistinctBy(item => item.Sent.BrokerOrderId))
                {
                    var sourceId = $"router-{sent.BrokerOrderId:N}";
                    var rejected = new OrderRejectedEvent { OrderId = sent.OrderId, BrokerOrderId = sent.BrokerOrderId, ReportTime = now, Text = text };
                    transaction.InsertEvent(EventRows.Row(rejected, ReportId(EventSource.Rules, sourceId), EventSource.Rules, sourceId, now, sent.Envelope.CorrelationId ?? sent.OrderId, sent.EventId, transactionId: transactionId));
                }

                transaction.Commit();
            }

            return (work, claimed);
        }

        private LedgerEvent Read(Guid tenantId, Event row) =>
            this.decoded.GetOrAdd((tenantId, row.EventId), _ => EventRows.Read(row));

        private void Record(LedgerPartition partition, Work work, IReadOnlyList<BrokerAnswer> answers)
        {
            var source = work.Broker;
            var fresh = answers.Where(answer => !work.Recorded.Contains((source, answer.SourceId))).ToArray();
            if (fresh.Length == 0)
            {
                return;
            }

            var now = this.timeProvider.GetUtcNow();
            var transactionId = Guid.CreateVersion7(now);
            using var transaction = partition.BeginTransaction();
            foreach (var answer in fresh)
            {
                var orderId = work.OrderId;
                var brokerOrderId = work.BrokerOrderId;
                BrokerAnswerEvent value = answer.ReportType switch
                {
                    ExecutionReportType.Accepted => new OrderAcceptedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = answer.ReportTime, Text = answer.Text },
                    ExecutionReportType.Fill => new ExecutionReportedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = answer.ReportTime, Text = answer.Text, ExecutionId = answer.SourceId, LegId = 1, Quantity = answer.Quantity ?? 0m, Price = answer.Price ?? 0m },
                    ExecutionReportType.Cancelled => new OrderCancelledEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = answer.ReportTime, Text = answer.Text },
                    ExecutionReportType.Rejected => new OrderRejectedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = answer.ReportTime, Text = answer.Text },
                    _ => new OrderExpiredEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, ReportTime = answer.ReportTime, Text = answer.Text },
                };
                transaction.InsertEvent(EventRows.Row(value, ReportId(source, answer.SourceId), source, answer.SourceId, answer.ReportTime, null, brokerOrderId, now, transactionId));
                work.Recorded.Add((source, answer.SourceId));
            }

            transaction.Commit();
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Order router: switched on, with {BrokerCount} broker(s).")]
        private partial void LogSwitchedOn(int brokerCount);

        [LoggerMessage(Level = LogLevel.Information, Message = "Order router: switched off; nothing more is sent.")]
        private partial void LogSwitchedOff();

        [LoggerMessage(Level = LogLevel.Debug, Message = "Order router, tenant {TenantId}: sent broker order {BrokerOrderId}: {Side} {Quantity} {Ticker}.")]
        private partial void LogSent(Guid tenantId, Guid brokerOrderId, BrokerSide side, decimal quantity, string ticker);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Order router: broker orders name {Broker}, which has no connection here; they wait.")]
        private partial void LogNoBroker(EventSource broker);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Order router: {Broker} failed (first for tenant {TenantId}); its orders are asked about again each pass. Logged again in an hour if it goes on.")]
        private partial void LogBrokerFailed(Exception exception, EventSource broker, Guid tenantId);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Order router: {Broker} isn't available ({Reason}); asked again next pass.")]
        private partial void LogBrokerUnavailable(EventSource broker, string reason);

        [LoggerMessage(Level = LogLevel.Information, Message = "Order router: {Broker} answers again.")]
        private partial void LogBrokerBack(EventSource broker);

        private sealed record Work(
            Guid BrokerOrderId,
            Guid OrderId,
            EventSource Broker,
            string AccountNumber,
            string Ticker,
            BrokerSide Side,
            decimal Quantity,
            OrderType OrderType,
            decimal? LimitPrice,
            decimal? StopPrice,
            TimeInForce TimeInForce,
            DateTimeOffset SentAt,
            long Sequence,
            bool IsPending,
            bool IsCancelRequested,
            string? BrokerOrderIdAtBroker,
            HashSet<(EventSource, string)> Recorded);
    }
}
