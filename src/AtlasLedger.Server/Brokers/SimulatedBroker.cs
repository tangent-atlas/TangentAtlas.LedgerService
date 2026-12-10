// <copyright file="SimulatedBroker.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Jobs;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// A broker that trades against the tenant's own price store: a market order fills at once, in full, at the latest
    /// price; a limit order is accepted and fills, in full, once the latest price reaches its limit; an order for a ticker
    /// without a price is rejected.  Fees per fill come from the settings.  It remembers what it was sent in memory only,
    /// so after a restart it has never heard of anything: the router then sends again what is still pending, as it would to
    /// a real broker that never received it.  Day orders don't expire.  It answers for the Play Money broker (its own
    /// source) and, in Development only and when the settings ask (<see cref="BrokerOptions.SimulateSchwab"/>), for Schwab
    /// too, so a demo household's Schwab account trades before the Schwab connection exists.
    /// </summary>
    public sealed class SimulatedBroker : IBroker
    {
        private readonly Ledger ledger;

        private readonly TimeProvider timeProvider;

        private readonly BrokerOptions options;

        private readonly ConcurrentDictionary<Guid, Known> orders = new ConcurrentDictionary<Guid, Known>();

        /// <summary>
        /// Initializes a new instance of the <see cref="SimulatedBroker"/> class.
        /// </summary>
        /// <param name="ledger">The ledger, for the tenants' prices.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="options">The settings.</param>
        public SimulatedBroker(Ledger ledger, TimeProvider timeProvider, IOptions<BrokerOptions> options)
            : this(ledger, timeProvider, options, EventSource.Simulator)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="SimulatedBroker"/> class, answering for a broker.
        /// </summary>
        /// <param name="ledger">The ledger, for the tenants' prices.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="options">The settings.</param>
        /// <param name="source">The broker it answers for: the Play Money broker, or (in Development) Schwab.</param>
        public SimulatedBroker(Ledger ledger, TimeProvider timeProvider, IOptions<BrokerOptions> options, EventSource source)
        {
            this.Source = source;
            ArgumentNullException.ThrowIfNull(options);
            this.ledger = ledger;
            this.timeProvider = timeProvider;
            this.options = options.Value;
        }

        /// <inheritdoc/>
        public EventSource Source { get; }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerReport>> PlaceAsync(BrokerOrderRequest order, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(order);
            var known = this.orders.GetOrAdd(order.ClientOrderId, _ => new Known(order));
            lock (known)
            {
                if (known.Reports.Count == 0)
                {
                    if (order.Legs.FirstOrDefault(leg => this.LatestPrice(order.TenantId, leg) is null) is { } unpriced)
                    {
                        known.Add(ExecutionReportType.Rejected, null, null, null, this.timeProvider.GetUtcNow(), $"No price for {unpriced.Ticker}.");
                    }
                    else
                    {
                        known.Add(ExecutionReportType.Accepted, null, null, null, this.timeProvider.GetUtcNow(), null);
                    }
                }

                this.TryFill(known);
                return Task.FromResult<IReadOnlyList<BrokerReport>>(known.Snapshot());
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerReport>> CancelAsync(BrokerOrderRequest order, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(order);
            if (!this.orders.TryGetValue(order.ClientOrderId, out var known))
            {
                return Task.FromResult<IReadOnlyList<BrokerReport>>(Array.Empty<BrokerReport>());
            }

            lock (known)
            {
                this.TryFill(known);
                if (!known.IsDone)
                {
                    known.Add(ExecutionReportType.Cancelled, null, null, null, this.timeProvider.GetUtcNow(), null);
                }

                return Task.FromResult<IReadOnlyList<BrokerReport>>(known.Snapshot());
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<BrokerReport>> GetReportsAsync(BrokerOrderRequest order, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(order);
            if (!this.orders.TryGetValue(order.ClientOrderId, out var known))
            {
                return Task.FromResult<IReadOnlyList<BrokerReport>>(Array.Empty<BrokerReport>());
            }

            lock (known)
            {
                this.TryFill(known);
                return Task.FromResult<IReadOnlyList<BrokerReport>>(known.Snapshot());
            }
        }

        private void TryFill(Known known)
        {
            var order = known.Order;
            if (known.IsDone)
            {
                return;
            }

            // At the next close (the close of the market day the order was accepted before), or at the close of the day it was
            // placed on (Play Money's run after the close); either once it is loaded.
            var fillTime = this.timeProvider.GetUtcNow();
            Func<BrokerLegRequest, decimal?> priceOf = leg => this.LatestPrice(order.TenantId, leg);
            if (this.options.SimulatedFills is SimulatedFills.AtNextClose or SimulatedFills.AtTheDaysClose)
            {
                var placed = known.Reports[0].ReportTime;
                var day = this.options.SimulatedFills == SimulatedFills.AtTheDaysClose && MarketCalendar.IsMarketDay(Trading.TradingWindow.DayOf(placed))
                    ? Trading.TradingWindow.DayOf(placed)
                    : MarketCalendar.NextCloseDay(placed);
                fillTime = MarketCalendar.CloseTime(day);
                priceOf = leg => this.ledger.FindPartition(order.TenantId)?.FindClosingPrice(SymbolScheme.Ticker, leg.Ticker, leg.QuoteCurrency, day)?.Close;
            }

            var prices = order.Legs.Select(leg => (Leg: leg, Price: priceOf(leg))).ToArray();
            if (prices.Any(item => item.Price is null))
            {
                return;
            }

            // A market order (or market on close) fills at once; a limit order (one leg) when the price reaches its limit.  Each
            // leg fills at its own price; the fees ride on the first.  Market on close fills at the close when fills wait for
            // the close (AtNextClose, AtTheDaysClose), and at the latest price otherwise, as the simulated feed has no close of its own.
            var isMarketable = order.OrderType is OrderType.Market or OrderType.MarketOnClose
                || (prices.Length == 1 && order.LimitPrice is { } limit && (prices[0].Leg.Side == OrderSide.Buy ? prices[0].Price <= limit : prices[0].Price >= limit));
            if (isMarketable)
            {
                var first = true;
                foreach (var (leg, price) in prices)
                {
                    known.Add(ExecutionReportType.Fill, leg.Quantity, price, first ? this.options.SimulatedFees : 0m, fillTime, null, leg.LegId);
                    first = false;
                }
            }
        }

        private decimal? LatestPrice(Guid tenantId, BrokerLegRequest leg) =>
            this.ledger.FindPartition(tenantId)?.FindPrice(SymbolScheme.Ticker, leg.Ticker, leg.QuoteCurrency) is { Last: > 0m } price ? price.Last : null;

        private sealed class Known
        {
            private readonly List<BrokerReport> reports = new List<BrokerReport>();

            public Known(BrokerOrderRequest order)
            {
                this.Order = order;
            }

            public BrokerOrderRequest Order { get; }

            [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "A read-only view of the reports; the list itself stays private.")]
            public IReadOnlyList<BrokerReport> Reports => this.reports;

            public bool IsDone => this.reports.Any(report => report.ReportType is ExecutionReportType.Fill or ExecutionReportType.Cancelled or ExecutionReportType.Rejected or ExecutionReportType.Expired);

            public void Add(ExecutionReportType type, decimal? quantity, decimal? price, decimal? fees, DateTimeOffset time, string? text, int legId = 1) =>
                this.reports.Add(new BrokerReport($"sim-{this.Order.ClientOrderId:N}-{this.reports.Count}", type, quantity, price, fees, time, text, legId));

            public BrokerReport[] Snapshot() => this.reports.ToArray();
        }
    }
}
