// <copyright file="SimulatedMarketFeed.cs" company="Tangent Atlas">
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
    using AtlasLedger.Server.Events;
    using AtlasLedger.Server.Switches;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Stands in for the market data feed of the simulated broker: in the tenants with an account at a simulated institution
    /// (one whose Source is <see cref="EventSource.Simulator"/>), moves the prices of what that broker could trade a few
    /// pennies at a time, a few symbols on each tick, from wherever the market left them (the last close the market history published; else the
    /// ticker's last trade; else $100).  Now and then, if asked, it sends a bad print.  It runs only while its switch
    /// (<see cref="ServiceSwitchboard.MarketFeed"/>) is on.
    /// </summary>
    /// <remarks>
    /// It is the simulated broker's feed, wherever it runs, in development or in production: a tenant with no account at a
    /// simulated institution is never priced by it, and neither is an asset held at a real institution.  Prices are a
    /// tenant's, by symbol, so in a tenant with both, an asset held at both takes the real market's price.
    /// A real feed replaces this class and nothing else.  Prices go straight into each holding tenant's lock-free price
    /// store: no transaction, no API, never persisted.  The rules engine reads them conflated, so the tick rate does not
    /// drive the cost of compliance.
    /// </remarks>
    internal sealed partial class SimulatedMarketFeed : BackgroundService
    {
        private const decimal OpeningPrice = 100m;

        private readonly Ledger ledger;

        private readonly MarketFeedOptions options;

        private readonly ServiceSwitch serviceSwitch;

        private readonly TimeProvider timeProvider;

        private readonly ILogger<SimulatedMarketFeed> logger;

        private readonly Dictionary<(string Scheme, string Code, string Currency), decimal> prices = new Dictionary<(string Scheme, string Code, string Currency), decimal>();

        // Events never change, so each is read once.
        private readonly System.Collections.Concurrent.ConcurrentDictionary<(Guid TenantId, Guid EventId), LedgerEvent> decoded = new System.Collections.Concurrent.ConcurrentDictionary<(Guid TenantId, Guid EventId), LedgerEvent>();

        /// <summary>
        /// Initializes a new instance of the <see cref="SimulatedMarketFeed"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="options">The feed's settings.</param>
        /// <param name="switchboard">The services' switches.</param>
        /// <param name="timeProvider">The clock its prices are stamped with.</param>
        /// <param name="logger">The logger.</param>
        public SimulatedMarketFeed(Ledger ledger, IOptions<MarketFeedOptions> options, ServiceSwitchboard switchboard, TimeProvider timeProvider, ILogger<SimulatedMarketFeed> logger)
        {
            this.ledger = ledger;
            this.options = options.Value;
            this.serviceSwitch = switchboard[ServiceSwitchboard.MarketFeed];
            this.timeProvider = timeProvider;
            this.logger = logger;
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

                    this.LogSwitchedOn(this.serviceSwitch.OnUntil);
                    await this.RunWhileOnAsync(stoppingToken).ConfigureAwait(false);
                    this.LogSwitchedOff();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        /// <summary>
        /// Ticks until the switch is off; it is checked every tick, so the feed stops within one tick interval.
        /// </summary>
        private async Task RunWhileOnAsync(CancellationToken stoppingToken)
        {
            var nextBadPrint = this.timeProvider.GetUtcNow() + this.options.BadPrintInterval;
            using var timer = new PeriodicTimer(this.options.TickInterval, this.timeProvider);
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false) && this.serviceSwitch.IsOn)
            {
                var now = this.timeProvider.GetUtcNow();
                var isBadPrint = this.options.BadPrintInterval > TimeSpan.Zero && now >= nextBadPrint;
                if (this.Tick(now, isBadPrint))
                {
                    nextBadPrint = now + this.options.BadPrintInterval;
                }
            }
        }

        /// <summary>
        /// Moves the simulated broker's prices once: some of them, by chance, and any not priced yet.
        /// </summary>
        /// <returns>True if a bad print was sent.</returns>
        private bool Tick(DateTimeOffset now, bool isBadPrint)
        {
            // Who holds what, read under each tenant's lock and released before publishing.  A ticker the feed hasn't
            // priced yet starts from its asset's last purchase or sale, so a tenant loaded with history isn't valued at $100 a share.
            var holders = new Dictionary<(string Scheme, string Code, string Currency), List<LedgerPartition>>();
            var openingPrices = new Dictionary<(string Scheme, string Code, string Currency), decimal>();
            var held = new HashSet<(string Scheme, string Code, string Currency)>();
            foreach (var partition in this.ledger.Partitions)
            {
                lock (partition.SyncRoot)
                {
                    // The last purchase or sale of each asset: a trade item's amount ÷ (quantity × factors), or a fill's price.
                    var lastTrades = new Dictionary<Guid, (DateTimeOffset EffectiveTime, decimal Price)>();
                    void Consider(Guid assetId, DateTimeOffset time, decimal price)
                    {
                        if (!lastTrades.TryGetValue(assetId, out var latest) || time > latest.EffectiveTime)
                        {
                            lastTrades[assetId] = (time, price);
                        }
                    }

                    var events = partition.Events.Select(row => this.decoded.GetOrAdd((partition.TenantId, row.EventId), _ => EventRows.Read(row))).ToArray();
                    var legs = events.OfType<OrderPlacedEvent>().SelectMany(order => order.Legs.Select(leg => (order.OrderId, leg.LegId, leg.AssetId))).ToDictionary(item => (item.OrderId, item.LegId), item => item.AssetId);
                    foreach (var value in events)
                    {
                        if (value is TradeEvent trade)
                        {
                            foreach (var item in trade.Items)
                            {
                                var asset = partition.FindAsset(item.AssetId);
                                var units = asset is null ? 0m : item.Quantity * asset.QuantityFactor * asset.PriceFactor;
                                if (asset is { AssetType: not AssetType.Cash } && units != 0m && item.Amount is { } amount)
                                {
                                    Consider(item.AssetId, trade.Envelope.EffectiveTime, Math.Abs(amount / units));
                                }
                            }
                        }
                        else if (value is ExecutionReportedEvent fill && legs.TryGetValue((fill.OrderId, fill.LegId), out var assetId))
                        {
                            Consider(assetId, fill.ReportTime, fill.Price);
                        }
                    }

                    // The simulated broker's market: only a tenant with an account at a simulated institution, and in it
                    // anything the simulated broker could trade except what is held at a real institution, whose price is
                    // the real market's (the last close).
                    var simulatedAccounts = partition.Accounts.Where(account => account.Institution?.Source == EventSource.Simulator).Select(account => account.AccountId).ToHashSet();
                    if (simulatedAccounts.Count == 0)
                    {
                        continue;
                    }

                    var heldAtRealInstitutions = partition.Positions.Where(position => position.Quantity != 0m && !simulatedAccounts.Contains(position.AccountId)).Select(position => position.AssetId).ToHashSet();
                    var heldAnywhere = partition.Positions.Where(position => position.Quantity != 0m).Select(position => position.AssetId).ToHashSet();
                    var quoteCurrencies = partition.Assets.ToDictionary(asset => asset.AssetId, asset => asset.QuoteCurrency);
                    var realTickers = partition.Symbols.Where(symbol => heldAtRealInstitutions.Contains(symbol.NodeId)).Select(symbol => (symbol.Scheme, symbol.Code)).ToHashSet();
                    foreach (var symbol in partition.Symbols)
                    {
                        // A currency's price comes from the initial prices, not the market; a symbol of anything but an
                        // asset has no quote currency to be priced in; an asset held at a real institution is the real
                        // market's to price, and so is its Play Money listing, which mirrors it.  A Play Money listing walks
                        // with its dollar listing: one price per ticker, published in both (PlayMoneyPrices).
                        if (symbol.Scheme == SymbolScheme.Currency || !quoteCurrencies.TryGetValue(symbol.NodeId, out var quoted) || heldAtRealInstitutions.Contains(symbol.NodeId))
                        {
                            continue;
                        }

                        var currency = PlayMoneyMarket.MirroredCurrency(quoted) ?? quoted;
                        if (currency != quoted && realTickers.Contains((symbol.Scheme, symbol.Code)))
                        {
                            continue;
                        }

                        var key = (symbol.Scheme, symbol.Code, currency);
                        if (symbol.Scheme == SymbolScheme.Ticker && lastTrades.TryGetValue(symbol.NodeId, out var lastTrade))
                        {
                            openingPrices.TryAdd(key, Math.Round(lastTrade.Price, 2));
                        }

                        if (heldAnywhere.Contains(symbol.NodeId))
                        {
                            held.Add(key);
                        }

                        if (!holders.TryGetValue(key, out var list))
                        {
                            holders[key] = list = new List<LedgerPartition>();
                        }

                        list.Add(partition);
                    }
                }
            }

            if (holders.Count == 0)
            {
                return false;
            }

            // A bad print goes only to a symbol nobody holds (as the deployment test's sample stock), so it is never a holding
            // a person sees jump; with none, it waits for the next tick.
            var unheld = holders.Keys.Where(key => !held.Contains(key)).ToArray();
            isBadPrint &= unheld.Length > 0;
            var badSymbol = isBadPrint ? unheld[Random.Shared.Next(unheld.Length)] : default;
            foreach (var (key, partitions) in holders)
            {
                // Where the price is now: what the tenants were last sent (a close, or this feed's last tick), unless that was a
                // bad print; then what this feed last sent; then the opening price.  A symbol no tenant has a price for is
                // priced at once, and a bad print is corrected on the next tick; any other symbol moves only by chance.
                var published = partitions[0].FindPrice(key.Scheme, key.Code, key.Currency)?.Last;
                var isUnpriced = published is null;
                var wasBad = published is <= 0m;
                var current = published is > 0m ? published.Value : this.prices.TryGetValue(key, out var previous) ? previous : openingPrices.GetValueOrDefault(key, OpeningPrice);
                var isBad = isBadPrint && key == badSymbol;
                var moves = Random.Shared.NextDouble() < this.options.MoveChance;
                if (!isUnpriced && !wasBad && !isBad && !moves)
                {
                    continue;
                }

                var next = moves ? Math.Max(0.01m, Math.Round(current + this.Move(), 2)) : current;
                this.prices[key] = next;
                var price = new Price { Scheme = key.Scheme, Code = key.Code, Currency = key.Currency, Last = isBad ? 0m : next, AsOf = now };
                foreach (var partition in partitions.Distinct())
                {
                    PlayMoneyPrices.Publish(partition, price);
                }
            }

            if (isBadPrint)
            {
                this.LogBadPrint(badSymbol.Scheme, badSymbol.Code);
            }

            return isBadPrint;
        }

        /// <summary>
        /// One move: a whole number of pennies (the smallest price step) from one up to the most allowed, up or down.
        /// </summary>
        private decimal Move()
        {
            var steps = Math.Max(1, (int)Math.Floor(this.options.MaximumMove * 100m));
            var size = Random.Shared.Next(1, steps + 1) / 100m;
            return Random.Shared.Next(2) == 0 ? -size : size;
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Market feed: switched on until {OnUntil}.")]
        private partial void LogSwitchedOn(DateTimeOffset? onUntil);

        [LoggerMessage(Level = LogLevel.Information, Message = "Market feed: switched off.")]
        private partial void LogSwitchedOff();

        [LoggerMessage(Level = LogLevel.Debug, Message = "Market feed: bad print for {Scheme}:{Code} (price 0); corrected on the next tick.")]
        private partial void LogBadPrint(string scheme, string code);
    }
}
