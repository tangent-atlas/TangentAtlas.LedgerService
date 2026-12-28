// <copyright file="StateMachineTradingTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Ranking;
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// The state machine end to end (state-machine design): the rules derive each pool's targets and an allocation for every
    /// asset away from its target; in the trading window, with the trading switch on, they send what isn't placed as
    /// orders; the Play Money Brokerage (in the test's process) fills them and the allocations go away.  The servers that trade run on a clock moved
    /// into a trading window.
    /// </summary>
    public sealed class StateMachineTradingTests
    {
        /// <summary>The Schwab account's number.</summary>
        private const string SchwabAccountNumber = "6044-5517";

        /// <summary>The rules, the feed and the router, but not the trading switch: allocations, never orders.</summary>
        private static readonly string[] Allocating =
        [
            "--Services:StartOn=rules,market-feed,broker",
            "--MarketFeed:TickInterval=00:00:00.100",
            "--Broker:PollInterval=00:00:00.100",
        ];

        /// <summary>The same, with the trading switch on.</summary>
        private static readonly string[] Trading =
        [
            "--Services:StartOn=rules,market-feed,broker,trading",
            "--MarketFeed:TickInterval=00:00:00.100",
            "--Broker:PollInterval=00:00:00.100",
        ];

        [Fact]
        public async Task TheRulesOrderWhatTheModelCallsForInTheWindowAndNothingTwice()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("AAA", "BBB");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            // The window is open and trading is on: the rules order both companies, one market-on-close order each, and the
            // Brokerage fills them at its close, without fees.
            var orders = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            Assert.All(orders.Orders, order => Assert.Equal((OrderSide.Buy, OrderOrigin.Rebalance, 0m), (order.Legs.Single().Side, order.Origin, order.Fees)));
            var events = await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken);
            Assert.All(events.Where(row => row.EventType is EventType.OrderPlaced or EventType.BrokerOrderSent), row => Assert.Equal(EventSource.Rules, row.Source));
            Assert.Equal(2, events.Count(row => row.EventType == EventType.BrokerOrderSent));

            // Filled, the account is where its model wants it: no allocation is left, and nothing more is ordered.
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 0);
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count == 3);
            var account = holdings.Accounts.Single();
            Assert.Equal((1_000_000m, "Joe 10", 0.5m, 0), (account.NetContributions, account.ModelName, account.TargetCash!.Value, account.Allocations!.Value));
            foreach (var holding in holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity))
            {
                // Bought in whole shares at the price of the moment: each within a point of its target.
                Assert.InRange(holding.Weight!.Value, holding.TargetWeight!.Value - 0.01m, holding.TargetWeight!.Value + 0.01m);
            }

            await Task.Delay(1_000, cancellationToken);
            Assert.Equal(2, await OrderRoutingTests.OrderCountAsync(tool, tenantId, cancellationToken));
        }

        [Fact]
        public async Task AnOrderIsKeyedOnWhatItIsSoTheRulesNeverWriteItTwice()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var clock = new TradingWindowClock();

            // The router is off: the orders stay open while the rules run again and again on every tick.
            var brokerage = new TestBrokerage(clock, ("AAA", 100m), ("BBB", 100m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,market-feed,trading", "--MarketFeed:TickInterval=00:00:00.100"], services => brokerage.AddTo(services));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            var orders = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2);
            await Task.Delay(2_000, cancellationToken);
            Assert.Equal(2, await OrderRoutingTests.OrderCountAsync(tool, tenantId, cancellationToken));

            // Each order's key is its account, asset, side and day; its allocation counts it as placed.
            var day = TradingWindow.DayOf(clock.GetUtcNow());
            var expected = new[] { "AAA", "BBB" }.Select(ticker => new OrderKey(Joe10Account.AccountId, Joe10Account.AssetIdOf(ticker), OrderSide.Buy).OrderIdOn(day)).Order();
            Assert.Equal(expected, orders.Orders.Select(order => order.OrderId).Order());
            var allocations = (await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations;
            Assert.All(allocations, allocation => Assert.Equal((allocation.Quantity, 0m), (allocation.Placed, allocation.Unplaced)));
        }

        [Fact]
        public async Task OutsideTheTradingWindowTheRulesAllocateAndOrderNothing()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = Priced(Allocating);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            // Two buys, each a balanced pair with the broker's dollars; with trading off, nothing is ordered.
            var found = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 2);
            Assert.All(found.Allocations, allocation =>
            {
                Assert.Equal((OrderSide.Buy, Joe10Account.AccountId, Joe10Account.DollarId), (allocation.Side, allocation.AccountId, allocation.SettlementAssetId));
                Assert.Equal(0m, allocation.Value + allocation.SettlementValue);
                Assert.Equal(allocation.Quantity, allocation.Unplaced);
            });
            Assert.InRange(found.Allocations.Sum(allocation => allocation.Value), 490_000m, 510_000m);
            Assert.Empty(found.Orders);

            // The same allocations reach the website through client sync, before any run: a holding shows where it is going.
            var open = await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<OpenAllocationDto>(tenantId, "OpenAllocation", cancellationToken), rows => rows.Count == 2);
            Assert.Equal(
                found.Allocations.Select(allocation => (allocation.AllocationId, allocation.AssetId, allocation.Side, allocation.Quantity)).OrderBy(item => item.AllocationId),
                open.Select(row => (row.AllocationId, row.AssetId, row.Side, row.Quantity)).OrderBy(item => item.AllocationId));
        }

        [Fact]
        public async Task ARestrictionOnThePortfolioKeepsItsCompanyOutAndLeavesItsWeightToCash()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = Priced(Allocating);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 2);

            // BBB restricted on the portfolio (the founder's rules, November 27): only AAA is bought; BBB's weight stays cash.
            await tool.ApplyAsync(tenantId, new LedgerScript().Insert("Restriction", new RestrictionDto { PortfolioId = Joe10Account.PortfolioId, Scheme = "Ticker", Code = "BBB" }), cancellationToken);
            var restricted = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 1);
            Assert.Equal((Joe10Account.AssetIdOf("AAA"), OrderSide.Buy), (restricted.Allocations.Single().AssetId, restricted.Allocations.Single().Side));
        }

        [Fact]
        public async Task ALineWithNoWeightIsNeitherBoughtNorSold()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = Priced(Allocating);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 2);

            // BBB's weight taken away (model-lines-design.md): still in the model, but not bought; only AAA is.
            var bbb = Joe10Account.AssetIdOf("BBB");
            var weight = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Single(row => row.AssetId == bbb);
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Weight", new { weight.ModelId, weight.AssetId }, new WeightDto { ModelId = weight.ModelId, AssetId = bbb, Fraction = null, RowVersion = weight.RowVersion }), cancellationToken);
            var found = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Count == 1);
            Assert.NotEqual(bbb, found.Allocations.Single().AssetId);
        }

        [Fact]
        public async Task AnAccountWithoutAModelIsNotAllocated()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = Priced(Allocating);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            var portfolio = (await tool.ListAsync<PortfolioDto>(tenantId, "Portfolio", cancellationToken)).Single();
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, new PortfolioDto { PortfolioId = portfolio.PortfolioId, ModelId = null, RowVersion = portfolio.RowVersion }), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count == 1);
            await Task.Delay(1_000, cancellationToken);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);
            Assert.Equal((null, null, null), (holdings.Accounts.Single().ModelId, holdings.Accounts.Single().TargetCash, holdings.Accounts.Single().Allocations));
        }

        [Fact]
        public async Task AReadOnlyAccountCountsInThePoolAndASaleItPutsOutOfReachIsABreach()
        {
            // A read-only IRA holds $1,000,000 and 20,000 BBB: the dollar pool is about $4,000,000.  BBB's target is a fifth of
            // it, so about 12,000 BBB should be sold, but the trading account holds none: a breach.  AAA's target
            // is more of the whole pool than the trading account's cash covers, so it is bought as far as that cash goes.
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = Priced(Allocating);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            var ira = Guid.NewGuid();
            var bbb = Joe10Account.AssetIdOf("BBB");
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Node", new NodeDto { NodeId = ira, DisplayName = "IRA", FullName = "IRA", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = ira, AccountType = AccountType.Brokerage, InstitutionId = Joe10Account.InstitutionId, ExternalAccountId = "IRA-1", IsReadOnly = true })
                    .Insert("Edge", new EdgeDto { ChildNodeId = ira, ParentNodeId = Joe10Account.PortfolioId, Position = 1, Since = new DateOnly(2026, 11, 6) }),
                cancellationToken);
            var day = new DateOnly(2026, 11, 6);
            await tool.CommitTransactionsAsync(
                tenantId,
                [
                    new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(new CashMovementEvent { AccountId = ira, TradeDate = day, Method = CashMethod.Ach, Items = [new ActivityItem(Joe10Account.DollarId, 3_000_000m, 3_000_000m)] }, Guid.NewGuid(), EventSource.Simulator, "ira-balance", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)] },
                    new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(new TradeEvent { AccountId = ira, TradeDate = day, SettlementDate = day.AddDays(1), ExecutionId = "ira-bbb", Items = [new ActivityItem(bbb, 20_000m, 2_000_000m, 100m, PositionEffect.Opening), new ActivityItem(Joe10Account.DollarId, -2_000_000m, -2_000_000m)] }, Guid.NewGuid(), EventSource.Simulator, "ira-bbb", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)] },
                ],
                cancellationToken);

            var alert = await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == BreachRules.Named(BreachRules.TargetUnreachable, bbb)),
                found => found is not null);
            Assert.Equal((Joe10Account.PortfolioId, AlertSeverity.Warning, "A target can't be reached."), (alert!.NodeId, alert.Severity, alert.Message));
            Assert.Contains("more shares sold than its trading account holds", alert.Detail, StringComparison.Ordinal);

            var allocation = Assert.Single((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);
            Assert.Equal((Joe10Account.AccountId, Joe10Account.AssetIdOf("AAA"), OrderSide.Buy), (allocation.AccountId, allocation.AssetId, allocation.Side));
            Assert.InRange(allocation.Value, 990_000m, 1_000_000m);
        }

        [Fact]
        public async Task APersonalIndexHoldsTheRankingsCompaniesOnceTheThermostatCanMeasureThem()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("CCC", "DDD", "EEE");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await MakeIndexAsync(tool, tenantId, companies: 2, cancellationToken);

            // No ranking: no members, no targets, nothing traded, and no error.
            await Task.Delay(1_000, cancellationToken);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);
            Assert.DoesNotContain(await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken), alert => alert.NodeId == Joe10Account.PortfolioId);

            // A ranking: the first two companies, by market value 60/40.  Their assets are created, keyed on CIK and currency.
            await PublishRankingAsync(server, cancellationToken, ("CCC", "1001", 600m), ("DDD", "1002", 400m), ("EEE", "1003", 300m));
            var ccc = SecurityKeys.ForCompany("1001", "USD");
            var ddd = SecurityKeys.ForCompany("1002", "USD");
            var assets = await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<AssetDto>(tenantId, "Asset", cancellationToken), found => found.Any(asset => asset.AssetId == ccc) && found.Any(asset => asset.AssetId == ddd));
            Assert.DoesNotContain(assets, asset => asset.AssetId == SecurityKeys.ForCompany("1003", "USD"));

            // Without closes there is no volatility to measure: nothing is allocated, and the thermostat says why.
            var measuring = await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.Count == 1);
            Assert.Equal((Joe10Account.PortfolioId, "USD", (decimal?)null), (measuring[0].PortfolioId, measuring[0].Currency, measuring[0].InvestedShare));
            Assert.StartsWith("Its volatility needs 2 daily returns", measuring[0].Reason, StringComparison.Ordinal);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);

            // Thirty closes moving 2% a day, up and down (about 32% a year): about half the account goes into the two
            // companies, 60/40, and the rules order it in the window.
            PublishCloses(server, tenantId, "USD", ("CCC", 0.02m), ("DDD", 0.02m), ("EEE", 0.02m));
            var measured = (await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.SingleOrDefault() is { InvestedShare: not null })).Single();
            Assert.InRange(measured.Volatility!.Value, 0.30m, 0.34m);
            Assert.InRange(measured.InvestedShare!.Value, 0.44m, 0.50m);
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AssetType == AssetType.Equity) == 2);
            var weights = holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity).ToDictionary(holding => holding.AssetId, holding => holding.Weight!.Value);
            Assert.InRange(weights.Values.Sum(), 0.44m, 0.50m);
            Assert.InRange(weights[ccc] / weights.Values.Sum(), 0.58m, 0.62m);

            // The model holds the weights it traded to, saved like any model's: each company a share of the whole portfolio,
            // 60/40 between them, and the next close its rebalance day.
            var saved = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Where(row => row.ModelId == Joe10Account.ModelId).ToDictionary(row => row.AssetId, row => row.Fraction!.Value);
            Assert.Equal(new[] { ccc, ddd }.Order(), saved.Keys.Order());
            Assert.InRange(saved.Values.Sum(), 0.44m, 0.50m);
            Assert.InRange(saved[ccc] / saved.Values.Sum(), 0.5999m, 0.6001m);
            Assert.NotNull((await tool.GetAsync<ModelDto>(tenantId, "Model", Joe10Account.ModelId.ToString(), cancellationToken)).RebalanceDay);

            // DDD restricted: the next company in rank, EEE, takes its place.
            await tool.ApplyAsync(tenantId, new LedgerScript().Insert("Restriction", new RestrictionDto { PortfolioId = Joe10Account.PortfolioId, Scheme = "Ticker", Code = "DDD" }), cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<AssetDto>(tenantId, "Asset", cancellationToken), found => found.Any(asset => asset.AssetId == SecurityKeys.ForCompany("1003", "USD")));
            var eee = SecurityKeys.ForCompany("1003", "USD");
            await OrderRoutingTests.WaitForAsync(
                () => tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken),
                found => found.Any(row => row.AssetId == ddd && row.Fraction == 0m) && found.Any(row => row.AssetId == eee && row.Fraction > 0m));   // DDD an explicit zero in the model
            await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).Where(item => item.NodeId == Joe10Account.PortfolioId).Select(item => item.Rule).ToArray(),
                rules => rules.Contains(BreachRules.Named(BreachRules.RestrictedHolding, ddd)));
        }

        [Fact]
        public async Task APersonalIndexTradesACompanyWhoseTickerAPersonAddedByHand()
        {
            // December 26: KO typed into a manual account froze every index that included it.  CCC is typed in here, as the
            // website adds it, and the index holds it as that listing.
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("CCC", "DDD");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            var typed = Guid.CreateVersion7();
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Node", new NodeDto { NodeId = typed, DisplayName = "CCC", FullName = "CCC", NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                    .Insert("Asset", new AssetDto { AssetId = typed, AssetType = AssetType.Fund, QuoteCurrency = "USD", QuantityFactor = 1m, PriceFactor = 1m })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "CCC", Currency = "USD", NodeId = typed }),
                cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await MakeIndexAsync(tool, tenantId, companies: 2, cancellationToken);
            await PublishRankingAsync(server, cancellationToken, ("CCC", "1001", 600m), ("DDD", "1002", 400m));
            PublishCloses(server, tenantId, "USD", ("CCC", 0.02m), ("DDD", 0.02m));

            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var weights = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Where(row => row.ModelId == Joe10Account.ModelId).Select(row => row.AssetId).Order();
            Assert.Equal(new[] { typed, SecurityKeys.ForCompany("1002", "USD") }.Order(), weights);
            Assert.DoesNotContain(await tool.ListAsync<AssetDto>(tenantId, "Asset", cancellationToken), asset => asset.AssetId == SecurityKeys.ForCompany("1001", "USD"));
        }

        [Fact]
        public async Task AtTheRunTheThermostatCountsTheDaysOwnPricesAndItsOrdersKeepThePriceTheyWereSizedAt()
        {
            // December 23: the measure was as of the last close, so a day's move reached the account a day late.  Pre-registration
            // §12: at the run, each holding's delayed price stands in for that day's close.
            var cancellationToken = TestContext.Current.CancellationToken;
            var clock = new MovableClock(new TimeOnly(11, 0));
            var brokerage = new TestBrokerage(clock, ("CCC", 100m), ("DDD", 100m));
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState()), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await MakeIndexAsync(tool, tenantId, companies: 2, cancellationToken);
            await PublishRankingAsync(server, cancellationToken, ("CCC", "1001", 600m), ("DDD", "1002", 400m));
            PublishCloses(server, tenantId, "USD", ("CCC", 0.02m), ("DDD", 0.02m));
            var ccc = SecurityKeys.ForCompany("1001", "USD");
            var ddd = SecurityKeys.ForCompany("1002", "USD");

            // In the morning the rows are written on the closes: about half in stocks.  Nothing trades.
            var morning = await RowsAsync(rows => rows.Count == 2);
            Assert.InRange(morning.Values.Sum(), 0.44m, 0.50m);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Orders);

            // By the run both have risen 20%: on the day's prices the stocks are far more volatile, and less goes into them today.
            // The run takes the prices the ledger has, so they are there before it opens.
            brokerage.Book.SetPrice("CCC", 120m);
            brokerage.Book.SetPrice("DDD", 120m);
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            await OrderRoutingTests.WaitForAsync(
                () => Task.FromResult(new[] { "CCC", "DDD" }.Select(ticker => partition.FindPrice(SymbolScheme.Ticker, ticker, "USD")?.Last).ToArray()),
                found => found.All(price => price == 120m));
            clock.MoveTo(new TimeOnly(15, 56));
            server.Services.GetRequiredService<RulesWakeups>().WakeAll();
            var orders = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var atTheRun = await RowsAsync(rows => rows.Count == 2);
            Assert.True(atTheRun.Values.Sum() < 0.35m, $"{atTheRun.Values.Sum()} in stocks");

            // The day is a rebalance day, and still each purchase is sized for a rise of the band, 0.5%, at the price it keeps.
            foreach (var assetId in new[] { ccc, ddd })
            {
                var leg = orders.Orders.Select(order => order.Legs.Single()).Single(leg => leg.AssetId == assetId);
                Assert.Equal((120m, Math.Floor(atTheRun[assetId] * 1_000_000m / (120m * 1.005m))), (leg.SizingPrice, leg.Quantity));
            }

            // The run is over: the measure is the closes' again, and the rows it traded stand.
            await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.Single().Volatility < 0.34m);
            brokerage.Book.SetPrice("CCC", 121m);
            await Task.Delay(1_000, cancellationToken);
            Assert.Equal(atTheRun, await RowsAsync(rows => rows.Count == 2));
            Assert.Equal(2, await OrderRoutingTests.OrderCountAsync(tool, tenantId, cancellationToken));

            Task<Dictionary<Guid, decimal>> RowsAsync(Func<Dictionary<Guid, decimal>, bool> until) => OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Where(row => row.ModelId == Joe10Account.ModelId).ToDictionary(row => row.AssetId, row => row.Fraction!.Value),
                until);
        }

        [Fact]
        public async Task APersonalIndexRankedByAnotherIndexHoldsThatRankingsCompanies()
        {
            // Founder, December 15: the portfolio page's "Ranked by" writes IndexModel.IndexCode, and the ledger draws the
            // members, and so the model's weights, from the ranking that code names.
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("CCC", "DDD", "EEE");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState()), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await MakeIndexAsync(tool, tenantId, companies: 2, cancellationToken);
            await PublishRankingAsync(server, "TA500Q", cancellationToken, ("EEE", "1003", 300m), ("CCC", "1001", 600m), ("DDD", "1002", 400m));
            await PublishRankingAsync(server, cancellationToken, ("CCC", "1001", 600m), ("DDD", "1002", 400m), ("EEE", "1003", 300m));
            PublishCloses(server, tenantId, "USD", ("CCC", 0.02m), ("DDD", 0.02m), ("EEE", 0.02m));
            var ccc = SecurityKeys.ForCompany("1001", "USD");
            var ddd = SecurityKeys.ForCompany("1002", "USD");
            var eee = SecurityKeys.ForCompany("1003", "USD");

            // By market value (TA500): CCC and DDD.
            await OrderRoutingTests.WaitForAsync(
                () => tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken),
                found => Held(found).SetEquals([ccc, ddd]));

            // Ranked by the other index: EEE and CCC, and DDD no longer held.
            var index = await tool.GetAsync<IndexModelDto>(tenantId, "IndexModel", Joe10Account.ModelId.ToString(), cancellationToken);
            index.IndexCode = "TA500Q";
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("IndexModel", new { index.ModelId }, index), cancellationToken);
            await OrderRoutingTests.WaitForAsync(
                () => tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken),
                found => Held(found).SetEquals([eee, ccc]));

            HashSet<Guid> Held(IEnumerable<WeightDto> rows) => [.. rows.Where(row => row.ModelId == Joe10Account.ModelId && row.Fraction > 0m && row.AssetId != CurrencyAssets.UnitedStatesDollarId).Select(row => row.AssetId)];
        }

        [Fact]
        public async Task APersonalIndexKeepsItsWeightsUntilTheMarketHistoryIsLoaded()
        {
            // December 12: after a restart, until the market history is loaded, the thermostat can't measure.  That isn't a
            // decision of no share: the rows the model held stay as they were, rather than being cleared.
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("CCC", "DDD", "EEE");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState()), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await MakeIndexAsync(tool, tenantId, companies: 2, cancellationToken);
            await PublishRankingAsync(server, cancellationToken, ("CCC", "1001", 600m), ("DDD", "1002", 400m), ("EEE", "1003", 300m));
            var ccc = SecurityKeys.ForCompany("1001", "USD");
            var ddd = SecurityKeys.ForCompany("1002", "USD");
            await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<AssetDto>(tenantId, "Asset", cancellationToken), found => found.Any(asset => asset.AssetId == ccc) && found.Any(asset => asset.AssetId == ddd));

            // The rows it held before the restart, and no closes yet.
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Weight", new WeightDto { ModelId = Joe10Account.ModelId, AssetId = ccc, Fraction = 0.282m })
                    .Insert("Weight", new WeightDto { ModelId = Joe10Account.ModelId, AssetId = ddd, Fraction = 0.188m }),
                cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.Count == 1);
            await Task.Delay(1_500, cancellationToken);

            var kept = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Where(row => row.ModelId == Joe10Account.ModelId).ToDictionary(row => row.AssetId, row => row.Fraction);
            Assert.Equal((0.282m, 0.188m), (kept[ccc], kept[ddd]));
        }

        [Fact]
        public async Task APersonalIndexHoldsWhatItDoesntPutInStocksInItsReserveAsset()
        {
            // The Play Money broker offers BIL, SGOV and TLT (founder, December 7, 2026).  A personal index at 15% with BIL as
            // its reserve asset: the thermostat puts about half in stocks, and the rest is bought as BIL, not left in cash.
            const string PlayMoney = CurrencyCode.PlayMoney;
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("AAA", "BBB", "CCC", "DDD", "BIL");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state, currency: PlayMoney), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.PlayMoneyListings(Joe10Account.InstitutionId), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            var bills = Joe10Account.AssetIdOf("BIL", PlayMoney);
            await MakeIndexAsync(tool, tenantId, companies: 2, cancellationToken);
            await SetReserveAsync(tool, tenantId, bills, cancellationToken);
            await PublishRankingAsync(server, cancellationToken, ("CCC", "1001", 600m), ("DDD", "1002", 400m));
            PublishCloses(server, tenantId, PlayMoney, ("CCC", 0.02m), ("DDD", 0.02m), ("BIL", 0.0001m), ("AAA", 0.02m));

            var measured = (await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.SingleOrDefault() is { InvestedShare: not null })).Single();
            Assert.Equal(PlayMoney, measured.Currency);
            Assert.InRange(measured.InvestedShare!.Value, 0.44m, 0.50m);
            Assert.InRange(measured.ReserveVolatility!.Value, 0m, 0.01m);
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 3 && found.Orders.All(order => order.Status == "Filled"));
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 3);
            var stocks = holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity).Sum(holding => holding.Weight!.Value);
            var reserve = holdings.Holdings.Single(holding => holding.AssetId == bills).Weight!.Value;
            Assert.InRange(stocks, 0.44m, 0.50m);
            Assert.InRange(stocks + reserve, 0.99m, 1.001m);   // whole shares leave a little cash; fills at a later tick can spend a hair more

            // A reserve that moves too much for the target: no blend meets it, nothing more is traded, and it is a breach.
            await SetReserveAsync(tool, tenantId, Joe10Account.AssetIdOf("AAA", PlayMoney), cancellationToken);
            var alert = await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == BreachRules.Named(BreachRules.VolatilityTargetUnreachable, PlayMoney)),
                found => found is not null);
            Assert.StartsWith("No blend of its stocks and AAA, its reserve asset, runs at or under its 15% target", alert!.Detail, StringComparison.Ordinal);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);
        }

        [Fact]
        public async Task ThePrimaryBrokerTradesAndASwitchLeavesTheOldBrokersHoldingsAlone()
        {
            // The demo's shape: the Joe 10's Play Money account holds Play Money, Schwab holds dollars, one model naming both
            // listings.  Founder, December 2: the model trades through the portfolio's primary broker; every other account
            // is counted and left alone.
            const string PlayMoney = CurrencyCode.PlayMoney;
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("AAA", "BBB");
            var schwabBrokerage = new TestBrokerage(brokerage.Clock, ("AAA", 100m), ("BBB", 100m));
            await using var server = ServerFixture.With(Trading, services =>
            {
                brokerage.AddTo(services, fillsAtOnce: true);
                schwabBrokerage.AddTo(services, EventSource.Schwab, fillsAtOnce: true);
            });
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state, currency: PlayMoney), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state, PlayMoney, alsoInDollars: true), cancellationToken);
            var schwab = await AddSchwabAsync(tool, tenantId, 0m, cancellationToken);   // its deposit is at its broker
            await schwabBrokerage.OpenAsync(tenantId, SchwabAccountNumber, 250_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 250_000m, cancellationToken, schwab);

            // The Play Money account is the primary: it buys the Play Money listings; Schwab is left alone, and the dollar
            // listings are a breach, not traded.
            var tickers = new[] { "AAA", "BBB" };
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var orders = await tool.GetOrdersAsync(tenantId, cancellationToken);
            Assert.Equal(tickers.Select(ticker => Joe10Account.AssetIdOf(ticker, PlayMoney)).Order(), orders.Orders.Select(order => order.Legs.Single().AssetId).Order());
            var alert = await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == BreachRules.Named(BreachRules.CurrencyNotAtPrimaryBroker, CurrencyCode.UnitedStatesDollar)),
                found => found is not null);
            Assert.Equal("Its model names securities in USD, and its primary broker holds nothing in USD.", alert!.Detail);
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 2);
            var play = holdings.Holdings.Where(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash).ToDictionary(holding => holding.AssetId, holding => holding.Quantity);

            // Switched to Schwab, with the Play Money account still holding its shares: Schwab buys the dollar listings, and
            // the Play Money account is left alone (nothing of it is sold).
            var portfolio = await tool.GetAsync<PortfolioDto>(tenantId, "Portfolio", Joe10Account.PortfolioId.ToString(), cancellationToken);
            portfolio.PrimaryAccountId = schwab;
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, portfolio), cancellationToken);
            holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 4);
            Assert.All(holdings.Holdings.Where(holding => holding.AccountId == schwab), holding => Assert.Equal(CurrencyCode.UnitedStatesDollar, holding.QuoteCurrency));
            Assert.Equal(play, holdings.Holdings.Where(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash).ToDictionary(holding => holding.AssetId, holding => holding.Quantity));
            Assert.All((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations, allocation => Assert.Equal(schwab, allocation.AccountId));
        }

        [Fact]
        public async Task TwoAccountsInOneCurrencyTradeThroughThePrimaryAndTheOtherIsCounted()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("AAA", "BBB");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);

            // Beside the Joe 10's account, a Schwab account with $250,000, in dollars too: the primary trades for the pool,
            // which is $1,250,000, half of it invested: one order per security, all of it for the primary.
            var schwab = await AddSchwabAsync(tool, tenantId, 250_000m, cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Any(holding => holding.AccountId == schwab));
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            var orders = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            Assert.All(orders.Orders.SelectMany(order => order.Legs.Single().Allocations), allocation => Assert.Equal(Joe10Account.AccountId, allocation.AccountId));
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 2);
            Assert.InRange(holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity).Sum(holding => holding.MarketValue!.Value), 600_000m, 650_000m);
            Assert.DoesNotContain(holdings.Holdings, holding => holding.AccountId == schwab && holding.AssetType != AssetType.Cash);

            // A name taken out of the model after the day's run has a target of zero: the primary will sell all of it, at the
            // next run (state-machine design §15).  Today it is out of balance, and no second order is written.
            var bbb = Joe10Account.AssetIdOf("BBB");
            var weight = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Single(item => item.AssetId == bbb);
            await tool.ApplyAsync(tenantId, new LedgerScript().Delete("Weight", new { weight.ModelId, weight.AssetId }, weight.RowVersion), cancellationToken);
            var waiting = await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Allocations.Any(allocation => allocation.AssetId == bbb && allocation.Side == OrderSide.Sell));
            Assert.Equal(2, waiting.Orders.Count);

            // Without a primary, two accounts could trade and neither is chosen: nothing is allocated, and the portfolio asks.
            var portfolio = await tool.GetAsync<PortfolioDto>(tenantId, "Portfolio", Joe10Account.PortfolioId.ToString(), cancellationToken);
            portfolio.PrimaryAccountId = null;
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, portfolio), cancellationToken);
            var alert = await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == BreachRules.NoPrimaryBroker),
                found => found is not null);
            Assert.Equal(Joe10Account.PortfolioId, alert!.NodeId);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Allocations);
        }

        [Fact]
        public async Task CashInAnotherAccountIsCountedButNeverSpent()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = Brokerage("AAA", "BBB");
            await using var server = InTheWindow(Trading, brokerage);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = OrderRoutingTests.ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await OrderRoutingTests.FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);

            // Half of the pool is to be invested, and $1,500,000 of its $2,500,000 is at Schwab, which isn't traded: the half is
            // $1,250,000 and the primary has $1,000,000.  Both purchases fill, in the model's mix, and its cash stays above zero.
            var schwab = await AddSchwabAsync(tool, tenantId, 1_500_000m, cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Any(holding => holding.AccountId == schwab));
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await OrderRoutingTests.WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 2);
            Assert.InRange(holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity).Sum(holding => holding.MarketValue!.Value), 980_000m, 1_000_000m);
            Assert.InRange(holdings.Holdings.Single(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType == AssetType.Cash).Quantity, 0m, 20_000m);
            Assert.DoesNotContain(await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken), alert => alert.Rule.StartsWith(BreachRules.TradeFailed, StringComparison.Ordinal));
        }

        private static ServerFixture InTheWindow(string[] args) => ServerFixture.With(args, services => services.AddSingleton<TimeProvider>(new TradingWindowClock()));

        /// <summary>A server priced by the Brokerage's quotes, which never fills an order (the router is off).</summary>
        private static ServerFixture Priced(string[] args) => ServerFixture.With(args, services => Brokerage("AAA", "BBB").AddTo(services));

        /// <summary>A server in the trading window, trading with the Brokerage, whose day closes at once.</summary>
        private static ServerFixture InTheWindow(string[] args, TestBrokerage brokerage) => ServerFixture.With(args, services => brokerage.AddTo(services, fillsAtOnce: true));

        /// <summary>A Brokerage in the trading window listing these securities at $100.</summary>
        private static TestBrokerage Brokerage(params string[] tickers) => new(new TradingWindowClock(), [.. tickers.Select(ticker => (ticker, 100m))]);

        private static async Task MakeIndexAsync(LedgerApiClient tool, Guid tenantId, int companies, CancellationToken cancellationToken)
        {
            var model = await tool.GetAsync<ModelDto>(tenantId, "Model", Joe10Account.ModelId.ToString(), cancellationToken);
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Update("Model", new { model.ModelId }, new ModelDto { ModelId = model.ModelId, Name = "Joe 2 at 15%", ModelKind = ModelKind.ConstantWeightIndex, CashRule = CashRule.None, Band = 0.005m, RowVersion = model.RowVersion })
                    .Insert("IndexModel", new IndexModelDto { ModelId = model.ModelId, Companies = companies, IndexCode = "TA500", VolatilityTarget = 0.15m }),
                cancellationToken);
        }

        private static Task PublishRankingAsync(ServerFixture server, CancellationToken cancellationToken, params (string Code, string Cik, decimal Billions)[] companies) =>
            PublishRankingAsync(server, "TA500", cancellationToken, companies);

        private static async Task PublishRankingAsync(ServerFixture server, string indexCode, CancellationToken cancellationToken, params (string Code, string Cik, decimal Billions)[] companies)
        {
            // A ranking whose rebalance closed long ago: in force now.  No market history: each company's value is as ranked.
            var ranking = new StoredRanking(
                new DateOnly(2026, 9, 11),
                new DateOnly(2026, 9, 11),
                [.. companies.Select((company, index) => new RankingEntry(index + 1, company.Code, company.Cik, company.Code + " Inc.", "NYSE", company.Billions * 1_000_000_000m))]);
            await server.Services.GetRequiredService<IRankingStore>().SaveAsync(indexCode, ranking, cancellationToken);
            await server.Services.GetRequiredService<RankingBook>().RefreshAsync(cancellationToken);
            server.Services.GetRequiredService<RulesWakeups>().WakeAll();
        }

        private static void PublishCloses(ServerFixture server, Guid tenantId, string currency, params (string Ticker, decimal Step)[] tickers)
        {
            // Thirty closes, up and down by a step, as the market history service would publish them.
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            var day = new DateOnly(2026, 9, 1);
            foreach (var (ticker, step) in tickers)
            {
                var price = 100m;
                for (var index = 0; index < 30; index++)
                {
                    price = index == 0 ? price : Math.Round(price * (index % 2 == 1 ? 1m + step : 1m - step), 6);
                    partition.PublishClosingPrice(new server::AtlasLedger.Model.Primary.ClosingPrice { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = currency, Date = day.AddDays(index), Close = price, AsOf = DateTimeOffset.UtcNow.AddDays(index - 60) });
                }
            }
        }

        private static async Task SetReserveAsync(LedgerApiClient tool, Guid tenantId, Guid? reserve, CancellationToken cancellationToken)
        {
            var portfolio = await tool.GetAsync<PortfolioDto>(tenantId, "Portfolio", Joe10Account.PortfolioId.ToString(), cancellationToken);
            portfolio.ReserveAssetId = reserve;
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, portfolio), cancellationToken);
        }

        private static async Task<Guid> AddSchwabAsync(LedgerApiClient tool, Guid tenantId, decimal deposit, CancellationToken cancellationToken)
        {
            var schwab = Guid.NewGuid();
            var institution = Guid.NewGuid();
            var since = new DateOnly(2026, 11, 6);
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Institution", new InstitutionDto { InstitutionId = institution, Name = "Charles Schwab", Source = EventSource.Schwab, SettlementAssetId = CurrencyAssets.UnitedStatesDollarId })
                    .Insert("Node", new NodeDto { NodeId = schwab, DisplayName = "Schwab", FullName = "Schwab individual", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = schwab, AccountType = AccountType.Brokerage, InstitutionId = institution, ExternalAccountId = SchwabAccountNumber })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = SchwabAccountNumber, NodeId = schwab })
                    .Insert("Edge", new EdgeDto { ChildNodeId = schwab, ParentNodeId = Joe10Account.PortfolioId, Position = 1, Since = since }),
                cancellationToken);
            if (deposit == 0m)
            {
                return schwab;
            }

            await tool.CommitTransactionsAsync(
                tenantId,
                [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(new CashMovementEvent { AccountId = schwab, TradeDate = since, Method = CashMethod.Ach, Items = [new ActivityItem(Joe10Account.DollarId, deposit, deposit)] }, Guid.NewGuid(), EventSource.Schwab, "schwab-deposit", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)] }],
                cancellationToken);
            return schwab;
        }
    }
}
