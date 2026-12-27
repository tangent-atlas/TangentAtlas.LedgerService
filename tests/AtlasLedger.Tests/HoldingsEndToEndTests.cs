// <copyright file="HoldingsEndToEndTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Xunit;

    /// <summary>
    /// The transaction log, end to end: the Joe 10 test account is built from a state file, loaded through the API like any
    /// script, and the rules add its transactions up into holdings, US dollars among them.
    /// </summary>
    public sealed class HoldingsEndToEndTests : IClassFixture<ServerFixture>
    {
        // Two companies at round prices: 60% and 40% of the stocks, half the account in stocks.
        private const string StateJson = """
            {
              "joe10": 1.0,
              "last_date": "2026-11-06",
              "portfolio": {
                "stocks_after": 0.5,
                "units": { "AAA": 0.003, "BBB": 0.0060006000600060006 },
                "weights": { "AAA": 0.6, "BBB": 0.4 }
              }
            }
            """;

        // The same holdings after the track has lost a fifth: the stocks are worth 0.4 of a value of 0.8, still half.
        private const string MovedStateJson = """
            {
              "joe10": 0.8,
              "last_date": "2026-11-06",
              "portfolio": {
                "stocks_after": 0.4,
                "units": { "AAA": 0.0024, "BBB": 0.0048004800480048005 },
                "weights": { "AAA": 0.6, "BBB": 0.4 }
              }
            }
            """;

        private readonly ServerFixture server;

        public HoldingsEndToEndTests(ServerFixture server)
        {
            this.server = server;
        }

        [Fact]
        public void TheStockShareAndPricesHoldWhenTheTracksValueHasMoved()
        {
            var state = ReadState(MovedStateJson);

            Assert.Equal(0.5m, state.StockShare);
            Assert.Equal([("AAA", 100m), ("BBB", 33.33m)], state.Holdings.Select(holding => (holding.Ticker, holding.Price)));
        }

        [Fact]
        public void TheStateFileGivesTheClosesPricesAndTheCloseInUtc()
        {
            var state = ReadState();

            Assert.Equal(new DateTimeOffset(2026, 11, 6, 21, 0, 0, TimeSpan.Zero), state.Close);   // 4 pm in New York, standard time
            Assert.Equal(new DateTimeOffset(2026, 7, 6, 20, 0, 0, TimeSpan.Zero), Joe10State.CloseOf(new DateOnly(2026, 7, 6)));   // daylight time
            Assert.Equal([("AAA", 100m), ("BBB", 33.33m)], state.Holdings.Select(holding => (holding.Ticker, holding.Price)));
        }

        [Fact]
        public void TheGenericJoe10NeedsNoStateFile()
        {
            // Tuesday, November 10, 2026, 8:30 pm in New York: the last close was that afternoon; on Sunday it was Friday's.
            var tuesday = Joe10State.Generic(new DateTimeOffset(2026, 11, 11, 1, 30, 0, TimeSpan.Zero));
            Assert.Equal(Joe10State.CloseOf(new DateOnly(2026, 11, 10)), tuesday.Close);
            Assert.Equal(Joe10State.CloseOf(new DateOnly(2026, 11, 6)), Joe10State.Generic(new DateTimeOffset(2026, 11, 8, 15, 0, 0, TimeSpan.Zero)).Close);
            Assert.Equal((10, 1m, 0.5m), (tuesday.Holdings.Count, tuesday.Holdings.Sum(holding => holding.Weight), tuesday.StockShare));
            Assert.Equal(50, Joe10Account.Purchases(tuesday, 1_000_000m).Sum(purchase => purchase.Shares) / 100);   // $50,000 each at $100
        }

        [Fact]
        public void PurchasesAreWholeSharesRoundedDownAndTheRestStaysInCash()
        {
            var purchases = Joe10Account.Purchases(ReadState(), 1_000_000m);

            Assert.Equal([("AAA", 3_000m), ("BBB", 6_000m)], purchases.Select(purchase => (purchase.Ticker, purchase.Shares)));   // 200,000 ÷ 33.33 = 6,000.6
            Assert.Equal(499_980m, purchases.Sum(purchase => purchase.Shares * purchase.Price));
        }

        [Fact]
        public void BuildingTwiceGivesTheSameScripts()
        {
            var state = ReadState();

            Assert.Equal(Text(Joe10Account.Reference(state)), Text(Joe10Account.Reference(state)));
            Assert.Equal(Text(Joe10Account.History(state, 1_000_000m)), Text(Joe10Account.History(state, 1_000_000m)));
            Assert.Equal(1 + 2, Joe10Account.History(state, 1_000_000m).Count);   // the deposit, then each purchase: one transaction each
            Assert.Equal(Text(Joe10Account.Trading(state, 1_000_000m)), Text(Joe10Account.Trading(state, 1_000_000m)));
        }

        [Fact]
        public async Task TheRulesAddTheTransactionsUpToHoldingsWithCashAsAnAssetLikeAnyOther()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(state, 1_000_000m), cancellationToken);

            var holdings = await WaitForAsync(tool, tenantId, found => found.Holdings.Count == 3, cancellationToken);
            Assert.Equal(3_000m, Quantity(holdings, Joe10Account.AssetIdOf("AAA")));
            Assert.Equal(6_000m, Quantity(holdings, Joe10Account.AssetIdOf("BBB")));
            var dollars = holdings.Holdings.Single(holding => holding.AssetId == Joe10Account.DollarId);
            Assert.Equal(AssetType.Cash, dollars.AssetType);
            Assert.Equal(500_020m, dollars.Quantity);
            Assert.Equal("Market", dollars.PriceSource);   // USD in USD = 1, from the initial prices, not assumed
            Assert.Equal(1m, dollars.Price);
            Assert.All(holdings.Holdings, holding => Assert.Equal("USD", holding.Currency));   // valued in the account's currency
            Assert.Equal(
                [("CAD", "CAD", 1m), ("EUR", "EUR", 1m), ("GBP", "GBP", 1m), ("PMD", "PMD", 1m), ("PMD", "USD", 0m), ("USD", "PMD", 0m), ("USD", "USD", 1m)],
                holdings.Rates.Select(rate => (rate.FromCurrency, rate.ToCurrency, rate.Rate)));   // the initial prices, Play Money's zeros among them; no cross rates assumed
            Assert.Equal(1_000_000m, holdings.Holdings.Sum(holding => holding.MarketValue!.Value));
            Assert.All(holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity), holding => Assert.Equal("LastTrade", holding.PriceSource));

            // Loading the history again changes nothing: each transaction is idempotent on its source and source ID.
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(state, 1_000_000m), cancellationToken);
            await Task.Delay(300, cancellationToken);   // a change would start a cycle; there is none to wait for
            holdings = await tool.GetHoldingsAsync(tenantId, cancellationToken);
            Assert.Equal(3_000m, Quantity(holdings, Joe10Account.AssetIdOf("AAA")));
            Assert.Equal(500_020m, Quantity(holdings, Joe10Account.DollarId));

            // An override sets a holding until it expires; the others are untouched.
            var now = DateTimeOffset.UtcNow;
            var overrideId = Guid.NewGuid();
            var overriding = new PositionOverrideEvent
            {
                AccountId = Joe10Account.AccountId,
                TradeDate = DateOnly.FromDateTime(now.UtcDateTime),
                ExpiresTime = now.AddHours(1),
                Reason = "The broker shows 2,500 until its correction posts tomorrow.",
                Items = [new ActivityItem(Joe10Account.AssetIdOf("AAA"), 2_500m, null)],
            };
            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(overriding, overrideId, EventSource.Operator, "override-1", now.AddMinutes(-5), now), cancellationToken);
            holdings = await WaitForAsync(tool, tenantId, found => Quantity(found, Joe10Account.AssetIdOf("AAA")) == 2_500m, cancellationToken);
            Assert.True(holdings.Holdings.Single(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA")).IsOverridden);
            Assert.Equal(6_000m, Quantity(holdings, Joe10Account.AssetIdOf("BBB")));
        }

        /// <summary>
        /// The whole test household: the Joe 10 portfolio holds its Play Money account, and the SPY Benchmark beside it holds a
        /// Play Money account of SPY; each portfolio's model governs its own account.  The tree is valid (every account in a
        /// portfolio), and a currency's 0 rate to another isn't taken for a bad price.
        /// </summary>
        [Fact]
        public async Task TheHouseholdAddsTheSpyBenchmarkBesideTheJoe10()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            var spy = new SpyState(500m, 0.6m, 0.25m);
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Household.Reference(state), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Household.Weights(spy), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(state, 1_000_000m), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Household.History(state, spy, 1_000_000m), cancellationToken);

            var holdings = await WaitForAsync(tool, tenantId, found => found.Accounts.Count == 2 && found.Holdings.Any(holding => holding.AssetId == Joe10Household.SpyId), cancellationToken);
            decimal Held(Guid accountId, Guid assetId) => holdings.Holdings.Single(holding => holding.AccountId == accountId && holding.AssetId == assetId).Quantity;
            Assert.Equal(1_200m, Held(Joe10Household.BenchmarkAccountId, Joe10Household.SpyId));   // 60% of $1,000,000 at $500
            Assert.Equal(400_000m, Held(Joe10Household.BenchmarkAccountId, Joe10Account.DollarId));

            AccountSummary Summary(Guid accountId) => holdings.Accounts.Single(account => account.AccountId == accountId);
            Assert.Equal("Joe 10", Summary(Joe10Account.AccountId).ModelName);
            Assert.Equal("SPY Benchmark", Summary(Joe10Household.BenchmarkAccountId).ModelName);

            // Watched for two seconds, since an alert comes a rules cycle or two after what raises it.
            var watchUntil = DateTimeOffset.UtcNow.AddSeconds(2);
            do
            {
                var alerts = await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken);
                Assert.DoesNotContain(alerts, alert => alert.Rule.StartsWith("PortfolioTree", StringComparison.Ordinal) || alert.Rule.StartsWith("InvalidPrice", StringComparison.Ordinal));
                await Task.Delay(100, cancellationToken);
            }
            while (DateTimeOffset.UtcNow < watchUntil);
        }

        /// <summary>
        /// The forward test's household (founder, December 17, 2026): three portfolios, each with its own Play Money account of
        /// $1,000,000 in Play Money, under its own model, with a valid tree.
        /// </summary>
        [Fact]
        public async Task TheForwardTestHouseholdHasThreeFundedPortfolios()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var start = new DateOnly(2026, 12, 1);     // a past day, since holdings count only what has settled by now
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            await tool.ApplyAsync(tenantId, ForwardTestHousehold.Reference(start), cancellationToken);
            await tool.ApplyAsync(tenantId, ForwardTestHousehold.Weights(), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, ForwardTestHousehold.Deposits(start, 1_000_000m), cancellationToken);

            var holdings = await WaitForAsync(tool, tenantId, found => found.Accounts.Count == 3 && found.Holdings.Count(holding => holding.AssetId == Joe10Account.CashIdOf(CurrencyCode.PlayMoney)) == 3, cancellationToken);
            var playMoney = Joe10Account.CashIdOf(CurrencyCode.PlayMoney);
            foreach (var member in ForwardTestHousehold.Members)
            {
                Assert.Equal(1_000_000m, holdings.Holdings.Single(holding => holding.AccountId == member.AccountId && holding.AssetId == playMoney).Quantity);
                Assert.Equal(member.Name, holdings.Accounts.Single(account => account.AccountId == member.AccountId).ModelName);
            }

            var indexes = await tool.ListAsync<IndexModelDto>(tenantId, "IndexModel", cancellationToken);
            Assert.Equal([("TA500", 20, 0.18m), ("TA500Q", 100, 0.18m)], indexes.OrderBy(index => index.Companies).Select(index => (index.IndexCode, index.Companies, index.VolatilityTarget)));
            var alerts = await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken);
            Assert.DoesNotContain(alerts, alert => alert.Rule.StartsWith("PortfolioTree", StringComparison.Ordinal));
        }

        /// <summary>
        /// The forward test's record (founder, December 17, 2026): a tenant's published snapshot is written as the day's file
        /// and latest.json, once per snapshot, and reads back as JSON naming its accounts.
        /// </summary>
        [Fact]
        public async Task TheForwardTestRecorderWritesEachNewSnapshotOnce()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(state, 1_000_000m), cancellationToken);
            await WaitForAsync(tool, tenantId, found => found.Accounts.Count == 1, cancellationToken);

            var sink = new MemorySink();
            var options = Microsoft.Extensions.Options.Options.Create(new server::AtlasLedger.Server.ForwardTest.ForwardTestOptions { TenantIds = [tenantId] });
            var store = (server::AtlasLedger.Server.Holdings.HoldingsStore)this.server.Services.GetService(typeof(server::AtlasLedger.Server.Holdings.HoldingsStore))!;
            var recorder = new server::AtlasLedger.Server.ForwardTest.ForwardTestRecorder(store, sink, options, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<server::AtlasLedger.Server.ForwardTest.ForwardTestRecorder>.Instance);

            var first = await recorder.WriteAsync(cancellationToken);
            var files = sink.Files.Keys.Order(StringComparer.Ordinal).ToArray();

            Assert.Equal(1, first);
            Assert.Equal(2, files.Length);
            Assert.Contains($"{tenantId}/latest.json", files);
            using var record = System.Text.Json.JsonDocument.Parse(sink.Files[$"{tenantId}/latest.json"]);
            Assert.Equal(tenantId, record.RootElement.GetProperty("tenantId").GetGuid());
            Assert.Contains(record.RootElement.GetProperty("accounts").EnumerateArray(), account => account.GetRawText().Contains(Joe10Account.AccountId.ToString(), StringComparison.OrdinalIgnoreCase));
            if (store.Find(tenantId)!.AsOf == record.RootElement.GetProperty("asOf").GetDateTimeOffset())
            {
                Assert.Equal(0, await recorder.WriteAsync(cancellationToken));   // nothing newer: nothing written
            }
        }

        [Fact]
        public void TheForwardTestRecordIsNamedForTheMarketDayItCloses()
        {
            // 11:00 pm and 1:00 am the next morning in New York both belong to December 31; 10:00 am is January 4's.
            Assert.Equal(new DateOnly(2026, 12, 31), server::AtlasLedger.Server.ForwardTest.ForwardTestRecorder.DayOf(new DateTimeOffset(2027, 1, 1, 4, 0, 0, TimeSpan.Zero)));
            Assert.Equal(new DateOnly(2026, 12, 31), server::AtlasLedger.Server.ForwardTest.ForwardTestRecorder.DayOf(new DateTimeOffset(2027, 1, 1, 6, 0, 0, TimeSpan.Zero)));
            Assert.Equal(new DateOnly(2027, 1, 4), server::AtlasLedger.Server.ForwardTest.ForwardTestRecorder.DayOf(new DateTimeOffset(2027, 1, 4, 15, 0, 0, TimeSpan.Zero)));
        }

        [Fact]
        public void TheBenchmarksShareInSpyIsTheThermostatsFromItsCloses()
        {
            // 22 closes: SPY alternating up and down 1%, so its daily returns' standard deviation is about 1% (about 16% a year).
            var path = Path.Combine(Path.GetTempPath(), $"spy-closes-{Guid.NewGuid():N}.json");
            var day = new DateOnly(2026, 10, 7);
            var rows = new List<string>();
            var adjusted = 500m;
            for (var index = 0; index < 22; index++, day = day.AddDays(1))
            {
                adjusted = index == 0 ? adjusted : adjusted * (index % 2 == 0 ? 1.01m : 0.99m);
                rows.Add($$"""{ "date": "{{day:yyyy-MM-dd}}", "close": {{(adjusted + 2m).ToString(System.Globalization.CultureInfo.InvariantCulture)}}, "adjusted_close": {{adjusted.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }""");
            }

            File.WriteAllText(path, $"[{string.Join(",", rows)}]");
            try
            {
                var close = day.AddDays(-1);
                var spy = SpyState.Read(path, close);
                Assert.InRange(spy.Volatility!.Value, 0.158m, 0.166m);
                Assert.Equal(Math.Min(1m, 0.15m / spy.Volatility.Value), spy.StockShare);
                Assert.Equal(adjusted + 2m, spy.Price);   // bought at the close, not the adjusted close
                Assert.Throws<InvalidOperationException>(() => SpyState.Read(path, close.AddDays(5)));   // no row for that close
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// What the rules derive is in the model's derived tables, which a client's Replica follows through sync: the
        /// positions, prices and net contributions arrive, an override changes the position in the Replica, and a client
        /// can't write them.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task TheDerivedTablesReachAReplicaThroughSync()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(state, 1_000_000m), cancellationToken);
            await WaitForAsync(tool, tenantId, found => found.Holdings.Count == 3, cancellationToken);

            var replica = new client::AtlasLedger.Model.Ledger();
            var sync = tool.Sync(replica, tenantId, new[] { "Position", "EffectivePrice", "AccountFlow" });
            Assert.Contains("Asset", sync.Tables);   // the positions' parents come with them
            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (sync.Partition.Positions.Count < 3 && DateTimeOffset.UtcNow < deadline)
            {
                await sync.SyncAsync(TimeSpan.FromSeconds(2), cancellationToken);
            }

            decimal Held(Guid assetId) => sync.Partition.Positions.Single(position => position.AssetId == assetId).Quantity;
            Assert.Equal(3_000m, Held(Joe10Account.AssetIdOf("AAA")));
            Assert.Equal(500_020m, Held(Joe10Account.DollarId));
            Assert.Equal(1m, sync.Partition.EffectivePrices.Single(price => price.AssetId == Joe10Account.DollarId).Price);
            Assert.Equal(1_000_000m, sync.Partition.AccountFlows.Single().NetContributions);

            var now = DateTimeOffset.UtcNow;
            var overriding = new PositionOverrideEvent
            {
                AccountId = Joe10Account.AccountId,
                TradeDate = DateOnly.FromDateTime(now.UtcDateTime),
                ExpiresTime = now.AddHours(1),
                Reason = "A test of the Replica following a change.",
                Items = [new ActivityItem(Joe10Account.AssetIdOf("AAA"), 2_500m, null)],
            };
            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(overriding, Guid.NewGuid(), EventSource.Operator, "override-replica", now.AddMinutes(-5), now), cancellationToken);
            deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (Held(Joe10Account.AssetIdOf("AAA")) != 2_500m && DateTimeOffset.UtcNow < deadline)
            {
                await sync.SyncAsync(TimeSpan.FromSeconds(2), cancellationToken);
            }

            Assert.Equal(2_500m, Held(Joe10Account.AssetIdOf("AAA")));
            Assert.Equal(6_000m, Held(Joe10Account.AssetIdOf("BBB")));
            var refused = await Assert.ThrowsAsync<LedgerApiException>(() => tool.ApplyAsync(tenantId, new LedgerScript().Insert("AccountFlow", new client::AtlasLedger.Model.AccountFlowDto { AccountId = Joe10Account.AccountId, NetContributions = 1m }), cancellationToken));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);   // the server writes derived tables; clients only read them
        }

        /// <summary>
        /// The market feed prices what a broker could trade from the broker's quotes, and each move reaches a client's Replica
        /// through sync like any other change: what the website's pages show as prices tick.  The same account at a broker
        /// the ledger doesn't reach (Schwab, here) is not priced by it.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task TheMarketFeedPricesFromTheBrokersQuotesThroughSync()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m), ("BBB", 100m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,market-feed", "--MarketFeed:TickInterval=00:00:00.100"], services => brokerage.AddTo(services));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var (tenantId, atSchwab) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(ReadState()), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(ReadState(), 1_000_000m), cancellationToken);
            await tool.ApplyAsync(atSchwab, Joe10Account.Reference(ReadState(), EventSource.Schwab), cancellationToken);
            await tool.CommitTransactionsAsync(atSchwab, Joe10Account.History(ReadState(), 1_000_000m), cancellationToken);

            var replica = new client::AtlasLedger.Model.Ledger();
            var sync = tool.Sync(replica, tenantId, new[] { "EffectivePrice" });
            var real = tool.Sync(new client::AtlasLedger.Model.Ledger(), atSchwab, new[] { "EffectivePrice" });
            var aaa = Joe10Account.AssetIdOf("AAA");
            decimal? PriceOf(Guid assetId) => sync.Partition.EffectivePrices.SingleOrDefault(price => price.AssetId == assetId)?.Price;

            // Each price the broker quotes reaches the Replica.
            foreach (var price in new[] { 100m, 100.05m, 99.98m })
            {
                brokerage.Book.SetPrice("AAA", price);
                var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
                while (PriceOf(aaa) != price && DateTimeOffset.UtcNow < deadline)
                {
                    await sync.SyncAsync(TimeSpan.FromSeconds(2), cancellationToken);
                }

                Assert.Equal(price, PriceOf(aaa));
            }

            Assert.Equal(1m, PriceOf(Joe10Account.DollarId));   // a currency's price is fixed: one dollar is a dollar

            // At Schwab, the feed leaves AAA alone: its price is its last trade's, as it was, however long the feed runs.
            await real.SyncAsync(TimeSpan.FromSeconds(2), cancellationToken);
            var lastTrade = real.Partition.EffectivePrices.Single(price => price.AssetId == aaa);
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            await real.SyncAsync(TimeSpan.FromMilliseconds(500), cancellationToken);
            var after = real.Partition.EffectivePrices.Single(price => price.AssetId == aaa);
            Assert.Equal((PriceSource.LastTrade, lastTrade.Price), (after.Source, after.Price));
        }

        /// <summary>
        /// A new household, as the website makes one: a Play Money brokerage account in cash only, so the Brokerage has nothing
        /// of theirs to quote.  The market feed and the importer go on ticking, and the ledger keeps serving (they once stopped
        /// it: the feed took the first of no securities).
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ANewHouseholdInCashLeavesTheLedgerRunning()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,market-feed,broker", "--MarketFeed:TickInterval=00:00:00.100"], services => brokerage.AddTo(services));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var (tenantId, householdId, institutionId, accountId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var cashId = CurrencyAssets.PlayMoneyId;
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Node", new NodeDto { NodeId = cashId, DisplayName = CurrencyCode.PlayMoney, FullName = "Play Money Dollar", NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                    .Insert("Asset", new AssetDto { AssetId = cashId, AssetType = AssetType.Cash, QuoteCurrency = CurrencyCode.PlayMoney, QuantityFactor = 1m, PriceFactor = 1m })
                    .Insert("Cash", new CashDto { AssetId = cashId, CashType = CashType.Currency, CurrencyCode = CurrencyCode.PlayMoney })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Currency, Code = CurrencyCode.PlayMoney, Currency = CurrencyCode.PlayMoney, NodeId = cashId })
                    .Insert("Institution", new InstitutionDto { InstitutionId = institutionId, Name = "Play Money Brokerage", Source = EventSource.Simulator, SettlementAssetId = cashId })
                    .Insert("Node", new NodeDto { NodeId = householdId, DisplayName = "Household", FullName = "Household", NodeStatus = NodeStatus.Active, NodeType = NodeType.Household })
                    .Insert("Node", new NodeDto { NodeId = accountId, DisplayName = "Brokerage", FullName = "Brokerage", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = accountId, AccountType = AccountType.Brokerage, InstitutionId = institutionId, ExternalAccountId = "PAPER-100010" })
                    .Insert("Edge", new EdgeDto { ChildNodeId = accountId, ParentNodeId = householdId, Position = 0, Since = new DateOnly(2026, 12, 1) }),
                cancellationToken);
            var opened = await tool.EnterOpeningBalanceAsync(tenantId, accountId, new OpeningBalanceRequest(Guid.NewGuid(), 1_000_000m), cancellationToken);

            // Many ticks of the feed and passes of the importer, with nothing to quote.
            await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken);
            using var health = await server.HttpClient.GetAsync(new Uri("health", UriKind.Relative), cancellationToken);

            Assert.Equal(TransactionStatus.Committed, opened.Status);
            Assert.Equal(HttpStatusCode.OK, health.StatusCode);
            Assert.Equal(1_000_000m, (await brokerage.AskAsync(tenantId, connection => brokerage.Book.GetAccountStateAsync(connection, new TangentAtlas.Brokers.BrokerAccountId("PAPER-100010"), cancellationToken))).Cash);
        }

        /// <summary>
        /// A Play Money brokerage account is opened at the Brokerage first, with nothing in it (founder, December 17), and
        /// gets its number there; then what was put in is added as its cash, which comes back as the Brokerage's record.
        /// Opening it again changes nothing.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task AnAccountIsOpenedAtTheBrokerageEmptyAndThenGivenItsCash()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,broker"], services => brokerage.AddTo(services));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var (tenantId, householdId, institutionId, accountId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var cashId = CurrencyAssets.PlayMoneyId;
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Node", new NodeDto { NodeId = cashId, DisplayName = CurrencyCode.PlayMoney, FullName = "Play Money Dollar", NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                    .Insert("Asset", new AssetDto { AssetId = cashId, AssetType = AssetType.Cash, QuoteCurrency = CurrencyCode.PlayMoney, QuantityFactor = 1m, PriceFactor = 1m })
                    .Insert("Cash", new CashDto { AssetId = cashId, CashType = CashType.Currency, CurrencyCode = CurrencyCode.PlayMoney })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Currency, Code = CurrencyCode.PlayMoney, Currency = CurrencyCode.PlayMoney, NodeId = cashId })
                    .Insert("Institution", new InstitutionDto { InstitutionId = institutionId, Name = "Play Money Brokerage", Source = EventSource.Simulator, SettlementAssetId = cashId })
                    .Insert("Node", new NodeDto { NodeId = householdId, DisplayName = "Household", FullName = "Household", NodeStatus = NodeStatus.Active, NodeType = NodeType.Household })
                    .Insert("Node", new NodeDto { NodeId = accountId, DisplayName = "Brokerage", FullName = "Brokerage", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = accountId, AccountType = AccountType.Brokerage, InstitutionId = institutionId, ExternalAccountId = "PAPER-100030" })
                    .Insert("Edge", new EdgeDto { ChildNodeId = accountId, ParentNodeId = householdId, Position = 0, Since = new DateOnly(2026, 12, 1) }),
                cancellationToken);
            var number = new TangentAtlas.Brokers.BrokerAccountId("PAPER-100030");

            // Each sign-in at the Brokerage replaces the one before, so the test signs in each time it looks.
            var opened = await tool.OpenBrokerAccountAsync(tenantId, accountId, cancellationToken);
            var again = await tool.OpenBrokerAccountAsync(tenantId, accountId, cancellationToken);
            var empty = (await brokerage.AskAsync(tenantId, connection => brokerage.Book.GetAccountStateAsync(connection, number, cancellationToken))).Cash;
            var cash = new HoldingsChangeRequest(Guid.NewGuid(), [], 1_000_000m);
            var funded = await tool.EnterHoldingsAsync(tenantId, accountId, cash, cancellationToken);
            var resent = await tool.EnterHoldingsAsync(tenantId, accountId, cash, cancellationToken);

            Assert.Equal("PAPER-100030", opened.AccountNumber);
            Assert.Equal(opened, again);
            Assert.Equal(0m, empty);
            Assert.Equal(TransactionStatus.Committed, funded.Status);
            Assert.Equal(TransactionStatus.AlreadyCommitted, resent.Status);
            Assert.Equal(1_000_000m, (await brokerage.AskAsync(tenantId, connection => brokerage.Book.GetAccountStateAsync(connection, number, cancellationToken))).Cash);
        }

        /// <summary>
        /// A holdings save the Brokerage refuses in part changes nothing, so saving it again, put right, doesn't double what was
        /// accepted the first time (December 26: AAPL 500, saved with MSFT 200.5, became 1,000).
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ARefusedHoldingsSaveChangesNothingSoSavingAgainDoesNotDoubleIt()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m), ("BBB", 100m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,broker"], services => brokerage.AddTo(services));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var (tenantId, householdId, institutionId, accountId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            var (aaa, bbb, cashId) = (Guid.NewGuid(), Guid.NewGuid(), CurrencyAssets.PlayMoneyId);
            var script = new LedgerScript()
                .Insert("Node", new NodeDto { NodeId = cashId, DisplayName = CurrencyCode.PlayMoney, FullName = "Play Money Dollar", NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                .Insert("Asset", new AssetDto { AssetId = cashId, AssetType = AssetType.Cash, QuoteCurrency = CurrencyCode.PlayMoney, QuantityFactor = 1m, PriceFactor = 1m })
                .Insert("Cash", new CashDto { AssetId = cashId, CashType = CashType.Currency, CurrencyCode = CurrencyCode.PlayMoney })
                .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Currency, Code = CurrencyCode.PlayMoney, Currency = CurrencyCode.PlayMoney, NodeId = cashId })
                .Insert("Institution", new InstitutionDto { InstitutionId = institutionId, Name = "Play Money Brokerage", Source = EventSource.Simulator, SettlementAssetId = cashId })
                .Insert("Node", new NodeDto { NodeId = householdId, DisplayName = "Household", FullName = "Household", NodeStatus = NodeStatus.Active, NodeType = NodeType.Household })
                .Insert("Node", new NodeDto { NodeId = accountId, DisplayName = "Brokerage", FullName = "Brokerage", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                .Insert("Account", new AccountDto { AccountId = accountId, AccountType = AccountType.Brokerage, InstitutionId = institutionId, ExternalAccountId = "PAPER-100040" })
                .Insert("Edge", new EdgeDto { ChildNodeId = accountId, ParentNodeId = householdId, Position = 0, Since = new DateOnly(2026, 12, 1) });
            foreach (var (assetId, ticker) in new[] { (aaa, "AAA"), (bbb, "BBB") })
            {
                script = script
                    .Insert("Node", new NodeDto { NodeId = assetId, DisplayName = ticker, FullName = ticker, NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                    .Insert("Asset", new AssetDto { AssetId = assetId, AssetType = AssetType.Equity, QuoteCurrency = CurrencyCode.PlayMoney, QuantityFactor = 1m, PriceFactor = 1m })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = CurrencyCode.PlayMoney, NodeId = assetId });
            }

            await tool.ApplyAsync(tenantId, script, cancellationToken);

            var refusal = await Record.ExceptionAsync(() => tool.EnterHoldingsAsync(tenantId, accountId, new HoldingsChangeRequest(Guid.NewGuid(), [new(aaa, 500m), new(bbb, 200.5m)], null), cancellationToken));
            var refused = await StateAsync();
            await tool.EnterHoldingsAsync(tenantId, accountId, new HoldingsChangeRequest(Guid.NewGuid(), [new(aaa, 500m), new(bbb, 200m)], null), cancellationToken);
            var saved = await StateAsync();

            Assert.NotNull(refusal);
            Assert.Empty(refused.Positions);
            Assert.Equal([("AAA", 500m), ("BBB", 200m)], saved.Positions.Select(position => (position.SecurityId, position.Quantity)));

            Task<TangentAtlas.Brokers.BrokerAccountState> StateAsync() =>
                brokerage.AskAsync(tenantId, connection => brokerage.Book.GetAccountStateAsync(connection, new TangentAtlas.Brokers.BrokerAccountId("PAPER-100040"), cancellationToken));
        }

        /// <summary>
        /// The website's sync, as the person it signs in: the tables its pages read (TangentAtlas.Web's LiveLedgers.Tables)
        /// in a tenant where the person is a user, with Ledger.Read; and a 404 for a tenant where they are not.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task APersonSyncsTheWebsitesTablesInTheirOwnTenantOnly()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var person = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Advisor);
            var (theirs, another) = (Guid.NewGuid(), Guid.NewGuid());
            var state = ReadState();
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            foreach (var tenantId in new[] { theirs, another })
            {
                await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
                await tool.CommitTransactionsAsync(tenantId, Joe10Account.History(state, 1_000_000m), cancellationToken);
            }

            await tool.ApplyAsync(theirs, Joe10Account.Weights(state), cancellationToken);
            var userId = Guid.NewGuid();
            await tool.ApplyAsync(
                theirs,
                new LedgerScript()
                    .Insert("User", new client::AtlasLedger.Model.UserDto { UserId = userId, IdentityIssuer = DevelopmentCallers.Issuer, IdentitySubject = DevelopmentCallers.AdvisorSubject })
                    .Insert("Favorite", new client::AtlasLedger.Model.FavoriteDto { UserId = userId, NodeId = Joe10Account.PortfolioId, Position = 0 }),
                cancellationToken);
            await WaitForAsync(tool, theirs, found => found.Holdings.Count == 3, cancellationToken);

            string[] website = ["Position", "EffectivePrice", "CurrencyRate", "AccountFlow", "AccountDay", "AccountStatistic", "Weight", "Symbol", "Institution", "Edge", "Portfolio", "PortfolioDay", "PortfolioStatistic", "Favorite", "Restriction", "TradeAllocation"];
            var sync = person.Sync(new client::AtlasLedger.Model.Ledger(), theirs, website);
            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (sync.Partition.Positions.Count < 3 && DateTimeOffset.UtcNow < deadline)
            {
                await sync.SyncAsync(TimeSpan.FromSeconds(2), cancellationToken);
            }

            Assert.Equal(3, sync.Partition.Positions.Count);
            Assert.NotEmpty(sync.Partition.CurrencyRates);
            Assert.NotEmpty(sync.Partition.Weights);
            Assert.Equal(Joe10Account.AccountId, sync.Partition.Accounts.Single().AccountId);
            Assert.Empty(sync.Partition.Events);   // only what the website asked for

            // The household's tree, and the Joe 10 portfolio's books: one account, so the same as the account's.
            while (sync.Partition.PortfolioStatistics.Count < 1 && DateTimeOffset.UtcNow < deadline.AddSeconds(15))
            {
                await sync.SyncAsync(TimeSpan.FromSeconds(2), cancellationToken);
            }

            Assert.Equal(2, sync.Partition.Edges.Count);
            Assert.Equal(Joe10Account.ModelId, sync.Partition.Portfolios.Single().ModelId);

            // Its books in the one currency its account holds (dollars, its base): the same as the account's.
            var account = sync.Partition.AccountStatistics.Single();
            var portfolio = sync.Partition.PortfolioStatistics.Single();
            Assert.Equal((Joe10Account.PortfolioId, CurrencyCode.UnitedStatesDollar, account.Currency), (portfolio.PortfolioId, portfolio.Currency, CurrencyCode.UnitedStatesDollar));
            Assert.Equal((account.From, account.Through, account.Value, account.Returns, account.TotalReturn, account.SharpeRatio), (portfolio.From, portfolio.Through, portfolio.Value, portfolio.Returns, portfolio.TotalReturn, portfolio.SharpeRatio));
            Assert.Equal(sync.Partition.AccountDays.Count, sync.Partition.PortfolioDays.Count);

            // The person's own favorites: the ledger tells them their user key (and no one else's); the tenant's users
            // aren't theirs to read.
            Assert.Equal(userId, await person.GetMyUserIdAsync(theirs, cancellationToken));
            Assert.Equal(Joe10Account.PortfolioId, sync.Partition.Favorites.Single(favorite => favorite.UserId == userId).NodeId);
            Assert.Equal(HttpStatusCode.NotFound, (await Assert.ThrowsAsync<LedgerApiException>(() => tool.GetMyUserIdAsync(theirs, cancellationToken))).StatusCode);   // a tool is no one

            var elsewhere = person.Sync(new client::AtlasLedger.Model.Ledger(), another, website);
            var refused = await Assert.ThrowsAsync<client::AtlasLedger.Model.Replica.LedgerSyncException>(() => elsewhere.SyncAsync(TimeSpan.Zero, cancellationToken));
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        }

        [Fact]
        public async Task TradingThroughOrdersReachesTheSameHoldingsAsBookingThePurchases()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var (direct, viaOrders) = (Guid.NewGuid(), Guid.NewGuid());
            var state = ReadState();
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            foreach (var tenantId in new[] { direct, viaOrders })
            {
                await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            }

            await tool.CommitTransactionsAsync(direct, Joe10Account.History(state, 1_000_000m), cancellationToken);
            await tool.CommitTransactionsAsync(viaOrders, Joe10Account.Trading(state, 1_000_000m), cancellationToken);

            // The rules book the fills as purchases (AAA's in two broker orders, each filled in two parts: four bookings).
            var expected = await WaitForAsync(tool, direct, found => found.Holdings.Count == 3, cancellationToken);
            var holdings = await WaitForAsync(tool, viaOrders, found => found.Holdings.Count == 3 && Quantity(found, Joe10Account.DollarId) == 500_020m, cancellationToken);
            Assert.Equal(
                expected.Holdings.Select(holding => (holding.AssetId, holding.Quantity, holding.CostBasis, holding.MarketValue)),
                holdings.Holdings.Select(holding => (holding.AssetId, holding.Quantity, holding.CostBasis, holding.MarketValue)));
            Assert.Equal(1_000_000m, holdings.Holdings.Sum(holding => holding.MarketValue!.Value));

            var orders = await tool.GetOrdersAsync(viaOrders, cancellationToken);
            Assert.Equal(2, orders.Orders.Count);
            Assert.All(orders.Orders, order => Assert.Equal(("Filled", 0m, 0m), (order.Status, order.Legs.Single().Unplaced, order.Legs.Single().Unallocated)));
            var aaa = orders.Orders.Single(order => order.Legs.Single().AssetId == Joe10Account.AssetIdOf("AAA"));
            Assert.Equal(["Filled", "Filled"], aaa.BrokerOrders.Select(brokerOrder => brokerOrder.Status));
            Assert.Equal((3_000m, 0m), (aaa.Legs.Single().Allocations.Single().Filled, aaa.Legs.Single().Allocations.Single().Remaining));
            using (var printed = new StringWriter())
            {
                await Commands.OrdersAsync(tool, viaOrders, printed, cancellationToken);
                Assert.Contains("Buy 3,000 AAA  filled 3,000, placed 3,000, unplaced 0", printed.ToString(), StringComparison.Ordinal);
            }

            // The fills post to holdings by derivation: nothing is written back.  Loading the trading events again changes
            // nothing: every event is idempotent on its source and source ID.
            var logged = (await tool.ListAsync<EventDto>(viaOrders, "Event", cancellationToken)).Count;
            Assert.DoesNotContain(await tool.ListAsync<EventDto>(viaOrders, "Event", cancellationToken), row => row.Source == EventSource.Rules);
            await tool.CommitTransactionsAsync(viaOrders, Joe10Account.Trading(state, 1_000_000m), cancellationToken);
            await Task.Delay(500, cancellationToken);
            Assert.Equal(logged, (await tool.ListAsync<EventDto>(viaOrders, "Event", cancellationToken)).Count);
            Assert.Equal(3_000m, Quantity(await tool.GetHoldingsAsync(viaOrders, cancellationToken), Joe10Account.AssetIdOf("AAA")));
        }

        [Fact]
        public async Task AnExchangeThatDoesNotBalanceIsLeftOutUntilCorrected()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var tool = new LedgerApiClient(this.server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.SetServiceAsync("rules", isOn: true, cancellationToken: cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(ReadState()), cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var lopsided = new TradeEvent
            {
                AccountId = Joe10Account.AccountId,
                TradeDate = DateOnly.FromDateTime(now.UtcDateTime),
                Items = [new ActivityItem(Joe10Account.AssetIdOf("AAA"), 10m, 1_000m), new ActivityItem(Joe10Account.DollarId, -900m, -900m)],
            };
            var lopsidedId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(lopsided, lopsidedId, EventSource.Simulator, "lopsided", now), cancellationToken);

            // It stays in the log, is left out of the holdings, and is reported as a problem until a correction fixes it.
            var holdings = await WaitForAsync(tool, tenantId, found => found.Problems.Count > 0, cancellationToken);
            var problem = holdings.Problems.Single();
            Assert.Equal(lopsidedId, problem.EventId);
            Assert.Contains("doesn't balance", problem.Problem, StringComparison.Ordinal);
            Assert.DoesNotContain(holdings.Holdings, holding => holding.AssetId == Joe10Account.AssetIdOf("AAA"));

            var corrected = new CorrectionEvent
            {
                AccountId = Joe10Account.AccountId,
                TradeDate = lopsided.TradeDate,
                Corrects = lopsidedId,
                Reason = "The cost was $1,000.",
                Items = [new ActivityItem(Joe10Account.AssetIdOf("AAA"), 10m, 1_000m), new ActivityItem(Joe10Account.DollarId, -1_000m, -1_000m)],
            };
            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(corrected, Guid.NewGuid(), EventSource.Operator, "fix-lopsided", now), cancellationToken);
            holdings = await WaitForAsync(tool, tenantId, found => found.Holdings.Any(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA")), cancellationToken);
            Assert.Equal((10m, -1_000m), (Quantity(holdings, Joe10Account.AssetIdOf("AAA")), Quantity(holdings, Joe10Account.DollarId)));
        }

        private static decimal Quantity(TenantHoldings holdings, Guid assetId) =>
            holdings.Holdings.Single(holding => holding.AssetId == assetId).Quantity;

        private static Joe10State ReadState(string json = StateJson)
        {
            var path = Path.Combine(Path.GetTempPath(), $"joe10-state-{Guid.NewGuid():N}.json");
            File.WriteAllText(path, json);
            try
            {
                return Joe10State.Read(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static string Text(IReadOnlyList<TransactionMessage> transactions) => EventMessages.WriteScript(transactions);

        private static string Text(LedgerScript script)
        {
            using var stream = new MemoryStream();
            script.WriteAsync(stream, CancellationToken.None).GetAwaiter().GetResult();
            return System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }

        private static async Task<TenantHoldings> WaitForAsync(LedgerApiClient api, Guid tenantId, Func<TenantHoldings, bool> condition, CancellationToken cancellationToken)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
            while (true)
            {
                try
                {
                    var holdings = await api.GetHoldingsAsync(tenantId, cancellationToken);
                    if (condition(holdings))
                    {
                        return holdings;
                    }
                }
                catch (LedgerApiException exception) when (exception.StatusCode == HttpStatusCode.Conflict && DateTimeOffset.UtcNow < deadline)
                {
                    // The rules haven't run for the tenant yet.
                }

                if (DateTimeOffset.UtcNow >= deadline)
                {
                    throw new TimeoutException("The holdings didn't reach the expected state in time.");
                }

                await Task.Delay(100, cancellationToken);
            }
        }

        private sealed class MemorySink : server::AtlasLedger.Server.ForwardTest.IForwardTestSink
        {
            public Dictionary<string, string> Files { get; } = [];

            public Task WriteAsync(string name, string json, CancellationToken cancellationToken)
            {
                this.Files[name] = json;
                return Task.CompletedTask;
            }
        }
    }
}
