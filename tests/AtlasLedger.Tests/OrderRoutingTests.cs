// <copyright file="OrderRoutingTests.cs" company="Tangent Atlas">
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
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using TangentAtlas.Brokers;
    using Xunit;

    /// <summary>
    /// Orders end to end: the router sends orders to the Play Money Brokerage (its books in the test's process) and records
    /// what it says, and the rules book the fills (the rules' own orders, from their allocations, are tested in
    /// StateMachineTradingTests).  Play Money takes market and market-on-close orders: a market-on-close order works until the
    /// close, so it stands for an order that is open.
    /// </summary>
    public sealed class OrderRoutingTests
    {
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

        private static readonly string[] Trading =
        [
            "--Services:StartOn=rules,market-feed,broker",
            "--MarketFeed:TickInterval=00:00:00.100",
            "--Broker:PollInterval=00:00:00.100",
        ];

        [Fact]
        public async Task TwoTenantsWithTheSameKeysAreSeparateOrdersAtTheBroker()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var state = ReadState();
            var (orderId, brokerOrderId) = (Guid.NewGuid(), Guid.NewGuid());
            var tenants = new[] { (TenantId: Guid.NewGuid(), Quantity: 10m, Number: "PAPER-200010"), (TenantId: Guid.NewGuid(), Quantity: 20m, Number: "PAPER-200020") };
            foreach (var (tenantId, _, number) in tenants)
            {
                await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);

                // An account number is the broker's, so each household's account has its own.
                var account = (await tool.ListAsync<AccountDto>(tenantId, "Account", cancellationToken)).Single();
                account.ExternalAccountId = number;
                await tool.ApplyAsync(tenantId, new LedgerScript().Update("Account", new { account.AccountId }, account), cancellationToken);
                await brokerage.OpenAsync(tenantId, number, 1_000_000m);
                await FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            }

            // The same order, allocation and broker order keys in both tenants (tenants share nothing), for different quantities.
            var now = DateTimeOffset.UtcNow;
            foreach (var (tenantId, quantity, _) in tenants)
            {
                await tool.ApplyAsync(tenantId, ManualOrder(orderId, quantity, brokerOrders: [(brokerOrderId, quantity, OrderType.Market, null)]), cancellationToken);
            }

            // Each fills for its own quantity: the broker saw two orders, not one sent twice.
            foreach (var (tenantId, quantity, number) in tenants)
            {
                var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.Status == "Filled");
                Assert.Equal(quantity, orders.Orders.Single().Legs.Single().Filled);
                Assert.Equal([quantity], (await OrdersAtBrokerAsync(brokerage, tenantId, number)).Select(order => order.Quantity));
            }
        }

        [Fact]
        public async Task AnOpenOrderCanBeCancelled()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            var (tool, tenantId) = await PricedTenantAsync(server, brokerage, cancellationToken);

            // Market on close, in the middle of the day: accepted, and not filled until the close.
            var (orderId, brokerOrderId) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(orderId, 10m, brokerOrders: [(brokerOrderId, 10m, OrderType.MarketOnClose, null)]), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.BrokerOrders.Single().Status == "Working");

            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(new CancelRequestedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId }, Guid.NewGuid(), EventSource.Operator, $"cancel-{brokerOrderId:N}", DateTimeOffset.UtcNow, correlationId: orderId), cancellationToken);
            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Single().BrokerOrders.Single().Status == "Cancelled");
            var order = orders.Orders.Single();
            Assert.Equal(("New", 0m, 10m), (order.Status, order.Legs.Single().Placed, order.Legs.Single().Unplaced));   // back to unplaced: nothing filled, nothing working
        }

        [Fact]
        public async Task TheLatestPriceIsTheBrokersQuoteAndANewDaysQuoteAtTheSamePriceIsStillNew()
        {
            // Founder, December 12: the latest price is the broker's.  A quote at yesterday's price is today's quote, not
            // yesterday's: skipped as unchanged, it would leave the price looking a day old.
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            var (_, tenantId) = await PricedTenantAsync(server, brokerage, cancellationToken);
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            await WaitForAsync(() => Task.FromResult(partition.FindPrice(SymbolScheme.Ticker, "AAA", CurrencyCode.UnitedStatesDollar)), found => found?.Last == 120m);

            var yesterday = DateTimeOffset.UtcNow.AddDays(-1);
            partition.PublishPrice(new server::AtlasLedger.Model.Primary.Price { Scheme = SymbolScheme.Ticker, Code = "AAA", Currency = CurrencyCode.UnitedStatesDollar, Last = 120m, AsOf = yesterday });
            var price = await WaitForAsync(() => Task.FromResult(partition.FindPrice(SymbolScheme.Ticker, "AAA", CurrencyCode.UnitedStatesDollar)), found => found?.AsOf > yesterday);

            Assert.Equal(120m, price!.Last);
        }

        [Fact]
        public async Task AnOrderTheBrokerAlreadyHasIsRecordedNotSentAgain()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            var (tool, tenantId) = await PricedTenantAsync(server, brokerage, cancellationToken);

            // As after a lost answer: the broker took one of our orders, and the ledger never heard back.  Play Money doesn't
            // keep our order ID, so the router finds it by what it is.  On the close, so nothing fills until the ledger has the
            // order: in life the ledger records an order as sent before the broker can have it, and a fill imported before
            // then is rightly the customer's own trade (a market order here was, now and then, on a slow machine: December 13).
            var connection = await brokerage.Book.OpenCustomerAsync(tenantId.ToString("N"), cancellationToken);
            var account = new BrokerAccountId(Joe10Account.ExternalAccountNumber);
            var previews = await brokerage.Book.PreviewAsync(connection, account, [new BrokerOrderRequest("lost", "AAA", BrokerSide.Buy, 10m, BrokerOrderType.MarketOnClose)], cancellationToken);
            await brokerage.Book.PlaceAsync(connection, account, previews, cancellationToken);
            var (orderId, known, fresh) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(orderId, 20m, brokerOrders: [(known, 10m, OrderType.MarketOnClose, null), (fresh, 10m, OrderType.MarketOnClose, null)]), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.BrokerOrders is { Count: 2 } sent && sent.All(order => order.Status == "Working"));
            brokerage.Book.CloseTheDay();

            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.Status == "Filled");
            Assert.Equal(2, (await OrdersAtBrokerAsync(brokerage, tenantId, Joe10Account.ExternalAccountNumber)).Count);   // the order it had was recorded, not sent again
            Assert.Equal((20m, 0m), (orders.Orders.Single().Legs.Single().Filled, orders.Orders.Single().Fees));
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Any(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA") && holding.Quantity == 20m));
            Assert.Equal(2_400m, holdings.Holdings.Single(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA")).CostBasis);   // 20 at $120
        }

        [Fact]
        public async Task AReplacedOrderStopsWorkingAndItsReplacementTrades()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            var (tool, tenantId) = await PricedTenantAsync(server, brokerage, cancellationToken);

            // Market on close works until the close; replaced by a market order for less, it is cancelled and the new one fills.
            var (original, replacement) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(original, 10m, brokerOrders: [(Guid.NewGuid(), 10m, OrderType.MarketOnClose, null)]), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.BrokerOrders.Single().Status == "Working");
            await tool.ApplyAsync(tenantId, ManualOrder(replacement, 6m, replaces: original, brokerOrders: [(Guid.NewGuid(), 6m, OrderType.Market, null)]), cancellationToken);

            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.IsFinished));
            var old = orders.Orders.Single(order => order.OrderId == original);
            var now = orders.Orders.Single(order => order.OrderId == replacement);
            Assert.Equal(("Replaced", replacement, "Cancelled"), (old.Status, old.ReplacedBy!.Value, old.BrokerOrders.Single().Status));
            Assert.Equal(("Filled", original, original), (now.Status, now.Replaces!.Value, now.ChainId));
        }

        [Fact]
        public async Task OneCancelsOtherAndOneTriggersOther()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            var (tool, tenantId) = await PricedTenantAsync(server, brokerage, cancellationToken);

            // One cancels other: a market order and one on the close; the market order fills, so the other is cancelled.
            var (market, resting) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(resting, 5m, brokerOrders: [(Guid.NewGuid(), 5m, OrderType.MarketOnClose, null)]), cancellationToken);
            await tool.ApplyAsync(tenantId, ManualOrder(market, 5m, link: new OrderLink(OrderLinkType.OneCancelsOther, [resting]), brokerOrders: [(Guid.NewGuid(), 5m, OrderType.Market, null)]), cancellationToken);

            // The cancellation and the fill arrive in separate rules cycles: wait for both, then check them.
            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found =>
                found.Orders.SingleOrDefault(order => order.OrderId == resting)?.BrokerOrders.Single().Status == "Cancelled" &&
                found.Orders.SingleOrDefault(order => order.OrderId == market)?.Status == "Filled");
            Assert.Equal("Filled", orders.Orders.Single(order => order.OrderId == market).Status);

            // Both in one batch: sent by itself first, the child could fill before its trigger arrived to hold it.
            // One triggers other: the child is held while its trigger (on the close) works, and is never sent.
            var (trigger, child) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, Together(ManualOrder(child, 3m, brokerOrders: [(Guid.NewGuid(), 3m, OrderType.Market, null)]), ManualOrder(trigger, 3m, link: new OrderLink(OrderLinkType.OneTriggersOther, [child]), brokerOrders: [(Guid.NewGuid(), 3m, OrderType.MarketOnClose, null)])), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault(order => order.OrderId == trigger)?.BrokerOrders.Single().Status == "Working");
            await Task.Delay(1_000, cancellationToken);
            Assert.Equal("Pending", (await tool.GetOrdersAsync(tenantId, cancellationToken)).Orders.Single(order => order.OrderId == child).BrokerOrders.Single().Status);

            // Its trigger cancelled without filling, the child is refused.
            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(new CancelRequestedEvent { OrderId = trigger }, Guid.NewGuid(), EventSource.Operator, $"cancel-{trigger:N}", DateTimeOffset.UtcNow, correlationId: trigger), cancellationToken);
            orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found =>
                found.Orders.Single(order => order.OrderId == child).BrokerOrders.Single().Status == "Rejected" &&
                found.Orders.Single(order => order.OrderId == trigger).Status == "Cancelled");
            Assert.Equal("Cancelled", orders.Orders.Single(order => order.OrderId == trigger).Status);

            // With a trigger that fills, the child is sent and fills.
            var (trigger2, child2) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, Together(ManualOrder(child2, 2m, brokerOrders: [(Guid.NewGuid(), 2m, OrderType.Market, null)]), ManualOrder(trigger2, 2m, link: new OrderLink(OrderLinkType.OneTriggersOther, [child2]), brokerOrders: [(Guid.NewGuid(), 2m, OrderType.Market, null)])), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault(order => order.OrderId == child2)?.Status == "Filled");
        }

        [Fact]
        public async Task AnOrderWithTwoLegsIsRefusedAtABrokerThatTakesOne()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (server, brokerage) = Start();
            await using var _ = server;
            var (tool, tenantId) = await PricedTenantAsync(server, brokerage, cancellationToken);

            // Buy 100 AAA and 50 BBB, in one order and one broker order: Play Money takes one security an order, so it is refused.
            var (orderId, brokerOrderId) = (Guid.NewGuid(), Guid.NewGuid());
            var (aaa, bbb) = (Joe10Account.AssetIdOf("AAA"), Joe10Account.AssetIdOf("BBB"));
            var order = new OrderPlacedEvent
            {
                OrderId = orderId,
                Origin = OrderOrigin.Manual,
                Legs =
                [
                    new OrderLeg(1, aaa, Instruction.Buy, [new AllocationItem(Joe10Account.AccountId, 100m)], PositionEffect.Opening),
                    new OrderLeg(2, bbb, Instruction.Buy, [new AllocationItem(Joe10Account.AccountId, 50m)], PositionEffect.Opening),
                ],
            };
            var sent = new BrokerOrderSentEvent { OrderId = orderId, BrokerOrderId = brokerOrderId, AccountId = Joe10Account.AccountId, Legs = [new BrokerLeg(1, 100m), new BrokerLeg(2, 50m)], OrderType = OrderType.Market, TimeInForce = TimeInForce.Day };
            var now = DateTimeOffset.UtcNow;
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .AppendEvent(order, orderId, EventSource.Operator, $"order-{orderId:N}", now, correlationId: orderId)
                    .AppendEvent(sent, brokerOrderId, EventSource.Operator, $"sent-{brokerOrderId:N}", now, correlationId: orderId, causationId: orderId),
                cancellationToken);

            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.BrokerOrders.Single().Status == "Rejected");
            Assert.Empty(await OrdersAtBrokerAsync(brokerage, tenantId, Joe10Account.ExternalAccountNumber));
        }

        /// <summary>Waits until the Joe 10's account holds this much cash: the Brokerage's deposit, brought in by the importer.</summary>
        /// <param name="tool">The tool.</param>
        /// <param name="tenantId">The household.</param>
        /// <param name="cash">The cash.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <param name="accountId">The account, if not the Joe 10's.</param>
        /// <returns>A task.</returns>
        internal static Task FundedAsync(LedgerApiClient tool, Guid tenantId, decimal cash, CancellationToken cancellationToken, Guid? accountId = null) =>
            WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Where(holding => holding.AccountId == (accountId ?? Joe10Account.AccountId) && holding.AssetType == AssetType.Cash).Sum(holding => holding.Quantity) == cash);

        internal static async Task<int> OrderCountAsync(LedgerApiClient tool, Guid tenantId, CancellationToken cancellationToken) =>
            (await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken)).Count(row => row.EventType is EventType.OrderPlaced or EventType.OrderReplaced);

        internal static async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> condition, [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            while (true)
            {
                try
                {
                    var found = await read();
                    if (condition(found))
                    {
                        return found;
                    }
                }
                catch (LedgerApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Conflict)
                {
                    // The rules haven't run for the tenant yet.
                }

                Assert.True(DateTimeOffset.UtcNow < deadline, $"The server did not get there within 20 seconds ({System.IO.Path.GetFileName(file)}, line {line}).");
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }
        }

        internal static Joe10State ReadState()
        {
            var path = Path.Combine(Path.GetTempPath(), $"joe10-state-{Guid.NewGuid():N}.json");
            File.WriteAllText(path, StateJson);
            try
            {
                return Joe10State.Read(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// A manual order of AAA for the Joe 10 account, with its broker orders, as events.
        /// </summary>
        private static LedgerScript ManualOrder(Guid orderId, decimal quantity, OrderLink? link = null, Guid? replaces = null, params (Guid BrokerOrderId, decimal Quantity, OrderType Type, decimal? Limit)[] brokerOrders)
        {
            var legs = new[] { new OrderLeg(1, Joe10Account.AssetIdOf("AAA"), Instruction.Buy, [new AllocationItem(Joe10Account.AccountId, quantity)]) };
            OrderPlacedEvent order = replaces is { } replaced
                ? new OrderReplacedEvent { OrderId = orderId, Replaces = replaced, Origin = OrderOrigin.Manual, Legs = legs, Link = link }
                : new OrderPlacedEvent { OrderId = orderId, Origin = OrderOrigin.Manual, Legs = legs, Link = link };
            var now = DateTimeOffset.UtcNow;
            var chain = replaces ?? orderId;
            var script = new LedgerScript().AppendEvent(order, orderId, EventSource.Operator, $"order-{orderId:N}", now, correlationId: chain);
            foreach (var (brokerOrderId, brokerQuantity, type, limit) in brokerOrders)
            {
                var sent = new BrokerOrderSentEvent
                {
                    OrderId = orderId,
                    BrokerOrderId = brokerOrderId,
                    AccountId = Joe10Account.AccountId,
                    Legs = [new BrokerLeg(1, brokerQuantity)],
                    OrderType = type,
                    LimitPrice = limit,
                    TimeInForce = type == OrderType.Limit ? TimeInForce.GoodTillCancelled : TimeInForce.Day,
                };
                script.AppendEvent(sent, brokerOrderId, EventSource.Operator, $"sent-{brokerOrderId:N}", now, correlationId: chain, causationId: orderId);
            }

            return script;
        }

        /// <summary>A server trading with a Play Money Brokerage in the test's process, both in the middle of a market day.</summary>
        private static (ServerFixture Server, TestBrokerage Brokerage) Start()
        {
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 120m), ("BBB", 60m));
            return (ServerFixture.With(Trading, services => brokerage.AddTo(services)), brokerage);
        }

        /// <summary>The household's orders today at the Brokerage, as it has them.</summary>
        private static async Task<IReadOnlyList<BrokerOrder>> OrdersAtBrokerAsync(TestBrokerage brokerage, Guid tenantId, string accountNumber)
        {
            var connection = await brokerage.Book.OpenCustomerAsync(tenantId.ToString("N"), CancellationToken.None);
            var today = brokerage.Book.Today;
            var orders = new List<BrokerOrder>();
            string? pageToken = null;
            do
            {
                var page = await brokerage.Book.GetOrdersAsync(connection, new BrokerAccountId(accountNumber), BrokerDateRange.Of(today), pageToken, CancellationToken.None);
                orders.AddRange(page.Items);
                pageToken = page.NextPageToken;
            }
            while (pageToken is not null);
            return orders;
        }

        /// <summary>
        /// A Joe 10 tenant with its deposit at the Brokerage, once the ledger has brought it in.
        /// </summary>
        private static async Task<(LedgerApiClient Tool, Guid TenantId)> PricedTenantAsync(ServerFixture server, TestBrokerage brokerage, CancellationToken cancellationToken)
        {
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 1_000_000m);
            await FundedAsync(tool, tenantId, 1_000_000m, cancellationToken);
            return (tool, tenantId);
        }

        private static LedgerScript Together(LedgerScript first, LedgerScript second)
        {
            foreach (var operation in second.Operations)
            {
                first.Operations.Add(operation);
            }

            return first;
        }
    }
}
