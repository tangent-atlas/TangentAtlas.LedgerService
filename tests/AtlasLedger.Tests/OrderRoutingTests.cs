// <copyright file="OrderRoutingTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Collections.Concurrent;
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
    using server::AtlasLedger.Server.Brokers;
    using Xunit;

    /// <summary>
    /// Trading end to end: the rules rebalance an account, the router sends the orders to a broker and records its reports,
    /// and the rules book the fills.  The simulated broker trades against the simulated feed's prices; a fake broker stands
    /// in for a real one that already has an order.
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
            "--MarketFeed:BadPrintInterval=1.00:00:00",
            "--Broker:PollInterval=00:00:00.100",
            "--Broker:SimulatedFees=1",
        ];

        [Fact]
        public async Task TheGeneratorOrdersWhatTheModelProposesAndNothingTwice()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            // The rules propose buying both companies with half the account, continuously; nothing is ordered yet.
            var proposed = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 2 });
            Assert.All(proposed.Proposals.Single().Trades, trade => Assert.Equal(OrderSide.Buy, trade.Side));
            Assert.Empty(proposed.Orders);

            // The generator writes them as orders, one broker order per account; the simulated broker fills each, $1 in fees.
            var generated = await tool.GenerateOrdersAsync(tenantId, cancellationToken);
            Assert.Equal((2, 2), (generated.Orders, generated.BrokerOrders));
            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));

            // The run is one transaction: both orders and their broker orders.  The router records each broker order's answers as one.
            var transactions = await EventTransportTests.ReadAllAsync(tool, tenantId, 0, cancellationToken);
            var run = Assert.Single(transactions, transaction => transaction.Events.Any(item => item.EventType == EventType.OrderPlaced));
            Assert.Equal(
                [EventType.OrderPlaced, EventType.BrokerOrderSent, EventType.OrderPlaced, EventType.BrokerOrderSent],
                run.Events.Select(item => item.EventType));
            Assert.All(transactions.SkipWhile(transaction => transaction != run).Skip(1), transaction => Assert.All(transaction.Events, item => Assert.Equal(EventSource.Simulator, item.Source)));
            Assert.All(orders.Orders, order => Assert.Equal((OrderSide.Buy, OrderOrigin.Rebalance, 1m), (order.Legs.Single().Side, order.Origin, order.Fees)));
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count == 3);
            var account = holdings.Accounts.Single();
            Assert.Equal((1_000_000m, "Joe 10", 0.5m), (account.NetContributions, account.ModelName, account.TargetCash!.Value));
            foreach (var holding in holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity))
            {
                // Bought at the price of the moment, in whole shares: each within a point of its target.
                Assert.InRange(holding.Weight!.Value, holding.TargetWeight!.Value - 0.01m, holding.TargetWeight!.Value + 0.01m);
            }

            // Filled, the account is where its model wants it (any drift since is inside the band): running again orders nothing.
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.Single().Trades.Count == 0);
            Assert.Equal(0, (await tool.GenerateOrdersAsync(tenantId, cancellationToken)).Orders);
            Assert.Equal(2, await OrderCountAsync(tool, tenantId, cancellationToken));
            using var printed = new StringWriter();
            await client::AtlasLedger.Client.Commands.HoldingsAsync(tool, tenantId, printed, cancellationToken);
            Assert.Contains("Paid in 1,000,000.00", printed.ToString(), StringComparison.Ordinal);
        }

        [Fact]
        public async Task ARestrictionOnThePortfolioKeepsItsCompanyOutAndLeavesItsWeightToCash()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 2 });

            // BBB restricted on the portfolio (the founder's rules, November 27): only AAA is bought; BBB's weight stays cash.
            var portfolio = (await tool.ListAsync<PortfolioDto>(tenantId, "Portfolio", cancellationToken)).Single();
            await tool.ApplyAsync(tenantId, new LedgerScript().Insert("Restriction", new RestrictionDto { PortfolioId = portfolio.PortfolioId, Scheme = "Ticker", Code = "BBB" }), cancellationToken);
            var restricted = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 1 });
            var trade = restricted.Proposals.Single().Trades.Single();
            Assert.Equal(OrderSide.Buy, trade.Side);
            var assets = await tool.ListAsync<SymbolDto>(tenantId, "Symbol", cancellationToken);
            Assert.Equal("AAA", assets.Single(symbol => symbol.NodeId == trade.AssetId && symbol.Scheme == "Ticker").Code);
        }

        [Fact]
        public async Task ALineWithNoWeightIsNeitherBoughtNorSold()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 2 });

            // BBB's weight taken away (model-lines-design.md): still in the model, but not bought; only AAA is.
            var bbb = Joe10Account.AssetIdOf("BBB");
            var weight = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Single(row => row.AssetId == bbb);
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Weight", new { weight.ModelId, weight.AssetId }, new WeightDto { ModelId = weight.ModelId, AssetId = bbb, Fraction = null, RowVersion = weight.RowVersion }), cancellationToken);
            var proposed = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 1 });
            Assert.NotEqual(bbb, proposed.Proposals.Single().Trades.Single().AssetId);
        }

        [Fact]
        public async Task OrdersWrittenBeforeTheRulesSeeThemAreNotWrittenAgain()
        {
            var cancellationToken = TestContext.Current.CancellationToken;

            // Prices every five seconds: still while it checks, so a move can't call for a top-up that looks like a repeat.
            await using var server = ServerFixture.With(["--Services:StartOn=rules,market-feed", "--MarketFeed:TickInterval=00:00:05", "--MarketFeed:BadPrintInterval=1.00:00:00"]);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 2 });

            // The broker is off, so the orders stay open; asked again at once, the generator either waits for the rules to
            // see its orders, or sees them and finds nothing more to order.  Either way, two orders in all.
            Assert.Equal(2, (await tool.GenerateOrdersAsync(tenantId, cancellationToken)).Orders);
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    Assert.Equal(0, (await tool.GenerateOrdersAsync(tenantId, cancellationToken)).Orders);
                }
                catch (LedgerApiException exception) when (exception.StatusCode == System.Net.HttpStatusCode.Conflict)
                {
                    // Not seen yet: try again.
                }

                await Task.Delay(50, cancellationToken);
            }

            Assert.Equal(2, await OrderCountAsync(tool, tenantId, cancellationToken));
            Assert.All((await tool.GetOrdersAsync(tenantId, cancellationToken)).Orders, order => Assert.Equal("Working", order.Status));
        }

        [Fact]
        public async Task APersonalIndexWaitsForClosesThenInvestsTheThermostatsShare()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);

            // A personal index at 15%, its portfolio's reserve asset none: the broker's cash.  Its lines are the whole mix (60/40); the thermostat
            // decides how much of the account they apply to.  (Until the index's lines are derived from the ranking, H.5, the
            // test writes them as weights.)
            var model = await tool.GetAsync<ModelDto>(tenantId, "Model", Joe10Account.ModelId.ToString(), cancellationToken);
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Update("Model", new { model.ModelId }, new ModelDto { ModelId = model.ModelId, Name = "AAA and BBB at 15%", ModelKind = ModelKind.ConstantWeightIndex, CashRule = CashRule.None, Band = 0.005m, RowVersion = model.RowVersion })
                    .Insert("IndexModel", new IndexModelDto { ModelId = model.ModelId, Companies = 2, IndexCode = "TA500", VolatilityTarget = 0.15m })
                    .Insert("Weight", new WeightDto { ModelId = model.ModelId, AssetId = Joe10Account.AssetIdOf("AAA"), Fraction = 0.6m })
                    .Insert("Weight", new WeightDto { ModelId = model.ModelId, AssetId = Joe10Account.AssetIdOf("BBB"), Fraction = 0.4m }),
                cancellationToken);

            // Without closes there is no volatility to measure: the account waits, and nothing is ordered.
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: true });
            Assert.Equal(0, (await tool.GenerateOrdersAsync(tenantId, cancellationToken)).Orders);
            Assert.DoesNotContain(await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken), alert => alert.Rule == "ModelNotTrading");
            var measuring = await WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.Count == 1);
            Assert.Equal((Joe10Account.PortfolioId, "USD", (decimal?)null), (measuring[0].PortfolioId, measuring[0].Currency, measuring[0].InvestedShare));
            Assert.StartsWith("Its volatility needs 2 daily returns", measuring[0].Reason, StringComparison.Ordinal);

            // Thirty closes moving 2% a day, up and down (about 32% a year), published as the market history service would:
            // about half the account is invested.
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            var day = new DateOnly(2026, 9, 1);
            foreach (var ticker in new[] { "AAA", "BBB" })
            {
                var price = 100m;
                for (var index = 0; index < 30; index++)
                {
                    price = index == 0 ? price : Math.Round(price * (index % 2 == 1 ? 1.02m : 0.98m), 6);
                    partition.PublishClosingPrice(new server::AtlasLedger.Model.Primary.ClosingPrice { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = "USD", Date = day.AddDays(index), Close = price, AsOf = DateTimeOffset.UtcNow.AddDays(index - 60) });
                }
            }

            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 2 });

            // The thermostat, as the website reads it: about 32% a year, so about half invested.
            var measured = (await WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.SingleOrDefault() is { InvestedShare: not null })).Single();
            Assert.InRange(measured.Volatility!.Value, 0.30m, 0.34m);
            Assert.InRange(measured.InvestedShare!.Value, 0.44m, 0.50m);
            Assert.Equal((new DateOnly(2026, 9, 30), (string?)null), (measured.Through, measured.Reason));
            var generated = await tool.GenerateOrdersAsync(tenantId, cancellationToken);
            Assert.Equal(2, generated.Orders);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AssetType == AssetType.Equity) == 2);
            var invested = holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity).Sum(holding => holding.Weight!.Value);
            Assert.InRange(invested, 0.44m, 0.50m);
        }

        [Fact]
        public async Task APersonalIndexHoldsWhatItDoesntPutInStocksInItsReserveAsset()
        {
            // The Play Money broker offers BIL, SGOV and TLT (founder, December 7, 2026).  A personal index at 15% with BIL as
            // its reserve asset: the thermostat puts about half in stocks, and the rest is bought as BIL, not left in cash.
            const string PlayMoney = CurrencyCode.PlayMoney;
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state, currency: PlayMoney), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.PlayMoneyListings(Joe10Account.InstitutionId), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m, PlayMoney), cancellationToken);
            var bills = Joe10Account.AssetIdOf("BIL", PlayMoney);
            var model = await tool.GetAsync<ModelDto>(tenantId, "Model", Joe10Account.ModelId.ToString(), cancellationToken);
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Update("Model", new { model.ModelId }, new ModelDto { ModelId = model.ModelId, Name = "Joe 10", ModelKind = ModelKind.ConstantWeightIndex, CashRule = CashRule.None, Band = 0.005m, RowVersion = model.RowVersion })
                    .Insert("IndexModel", new IndexModelDto { ModelId = model.ModelId, Companies = 2, IndexCode = "TA500", VolatilityTarget = 0.15m }),
                cancellationToken);
            await SetReserveAsync(tool, tenantId, bills, cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state, PlayMoney, relative: true), cancellationToken);

            // Thirty closes: the stocks move 2% a day (about 32% a year), BIL a hundredth of a percent.
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            var day = new DateOnly(2026, 9, 1);
            foreach (var (ticker, step) in new[] { ("AAA", 0.02m), ("BBB", 0.02m), ("BIL", 0.0001m) })
            {
                var price = 100m;
                for (var index = 0; index < 30; index++)
                {
                    price = index == 0 ? price : Math.Round(price * (index % 2 == 1 ? 1m + step : 1m - step), 6);
                    partition.PublishClosingPrice(new server::AtlasLedger.Model.Primary.ClosingPrice { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = PlayMoney, Date = day.AddDays(index), Close = price, AsOf = DateTimeOffset.UtcNow.AddDays(index - 60) });
                }
            }

            var measured = (await WaitForAsync(() => tool.ListAsync<PortfolioThermostatDto>(tenantId, "PortfolioThermostat", cancellationToken), found => found.SingleOrDefault() is { InvestedShare: not null })).Single();
            Assert.Equal(PlayMoney, measured.Currency);
            Assert.InRange(measured.InvestedShare!.Value, 0.44m, 0.50m);
            Assert.InRange(measured.ReserveVolatility!.Value, 0m, 0.01m);
            var proposals = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Proposals.SingleOrDefault() is { IsWaiting: false, Trades.Count: 3 });
            Assert.Contains(proposals.Proposals.Single().Trades, trade => trade.AssetId == bills && trade.Side == OrderSide.Buy);

            Assert.Equal(3, (await tool.GenerateOrdersAsync(tenantId, cancellationToken)).Orders);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 3 && found.Orders.All(order => order.Status == "Filled"));
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count(holding => holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 3);
            var stocks = holdings.Holdings.Where(holding => holding.AssetType == AssetType.Equity).Sum(holding => holding.Weight!.Value);
            var reserve = holdings.Holdings.Single(holding => holding.AssetId == bills).Weight!.Value;
            Assert.InRange(stocks, 0.44m, 0.50m);
            Assert.InRange(stocks + reserve, 0.99m, 1.001m);   // whole shares leave a little cash; fills at a later tick can spend a hair more

            // A reserve asset the broker doesn't offer: nothing more is traded, and the portfolio is alerted.
            await SetReserveAsync(tool, tenantId, Joe10Account.AssetIdOf("AAA", PlayMoney), cancellationToken);
            var alert = await WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == "ModelTargetsUnreachable"),
                found => found is not null);
            Assert.Contains("AAA: Play Money Brokerage doesn't offer the reserve asset, so nothing is traded; choose one it offers.", alert!.Detail, StringComparison.Ordinal);
            Assert.StartsWith("No blend of its stocks and AAA, its reserve asset, runs at or under its 15% target", alert.Detail, StringComparison.Ordinal);   // and AAA moves too much anyway
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Proposals.Single().Trades);
        }

        [Fact]
        public async Task AnAccountWithoutAModelIsNotRebalanced()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            var portfolio = (await tool.ListAsync<PortfolioDto>(tenantId, "Portfolio", cancellationToken)).Single();
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, new PortfolioDto { PortfolioId = portfolio.PortfolioId, ModelId = null, RowVersion = portfolio.RowVersion }), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            // The weights and the prices are all there; without a model nothing is proposed, so nothing is ordered.
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count == 1);
            await Task.Delay(1_000, cancellationToken);
            Assert.Empty((await tool.GetOrdersAsync(tenantId, cancellationToken)).Proposals);
            Assert.Equal(0, (await tool.GenerateOrdersAsync(tenantId, cancellationToken)).Orders);
            Assert.Equal((null, null, null), (holdings.Accounts.Single().ModelId, holdings.Accounts.Single().TargetCash, holdings.Accounts.Single().ProposedTrades));
        }

        [Fact]
        public async Task AReadOnlyAccountCountsInThePoolAndATargetItPutsOutOfReachRaisesAnAlert()
        {
            // model-rules.md rules 2 and 5: a read-only account's $3,000,000 counts in the dollar pool, so the targets are far
            // more than the Play Money account's $1,000,000 can buy.  It buys what it can, and the portfolio is alerted.
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            var ira = Guid.NewGuid();
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Node", new NodeDto { NodeId = ira, DisplayName = "IRA", FullName = "IRA", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = ira, AccountType = AccountType.Brokerage, InstitutionId = Joe10Account.InstitutionId, ExternalAccountId = "IRA-1", IsReadOnly = true })
                    .Insert("Edge", new EdgeDto { ChildNodeId = ira, ParentNodeId = Joe10Account.PortfolioId, Position = 1, Since = new DateOnly(2026, 11, 6) }),
                cancellationToken);
            await tool.CommitTransactionsAsync(
                tenantId,
                [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(new CashMovementEvent { AccountId = ira, TradeDate = new DateOnly(2026, 11, 6), Method = CashMethod.Ach, Items = [new ActivityItem(Joe10Account.DollarId, 3_000_000m, 3_000_000m)] }, Guid.NewGuid(), EventSource.Simulator, "ira-balance", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)] }],
                cancellationToken);

            var alert = await WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == "ModelTargetsUnreachable"),
                found => found is not null);
            Assert.Equal((Joe10Account.PortfolioId, AlertSeverity.Warning, "Some of a model's targets can't be reached.", "USD: the trading account hasn't the cash to reach every target."), (alert!.NodeId, alert.Severity, alert.Message, alert.Detail));

            // The Play Money account still buys what it can: nearly all its cash.
            var proposals = await tool.GetOrdersAsync(tenantId, cancellationToken);
            var proposal = Assert.Single(proposals.Proposals);
            Assert.Equal((Joe10Account.AccountId, false, 2), (proposal.AccountId, proposal.IsWaiting, proposal.Trades.Count));
            Assert.All(proposal.Trades, trade => Assert.Equal(OrderSide.Buy, trade.Side));
        }

        [Fact]
        public async Task ThePrimaryBrokerTradesAndASwitchLeavesTheOldBrokersHoldingsAlone()
        {
            // The demo's shape: the Joe 10's Play Money account holds Play Money, Schwab holds dollars, one model naming both
            // listings (PMD|AAA and USD|AAA are two securities).  Founder, December 2: the model trades through the portfolio's
            // primary broker, and every other account is left alone.
            const string PlayMoney = CurrencyCode.PlayMoney;
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With([.. Trading, "--Broker:SimulateSchwab=true"]);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state, currency: PlayMoney), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m, PlayMoney), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state, PlayMoney, alsoInDollars: true), cancellationToken);   // the weights name both listings: each currency is its own pool
            var schwab = Guid.NewGuid();
            var schwabInstitution = Guid.NewGuid();
            var since = new DateOnly(2026, 11, 6);
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Institution", new InstitutionDto { InstitutionId = schwabInstitution, Name = "Charles Schwab", Source = EventSource.Schwab, SettlementAssetId = CurrencyAssets.UnitedStatesDollarId })
                    .Insert("Node", new NodeDto { NodeId = schwab, DisplayName = "Schwab", FullName = "Schwab individual", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = schwab, AccountType = AccountType.Brokerage, InstitutionId = schwabInstitution, ExternalAccountId = "6044-5517" })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = "6044-5517", NodeId = schwab })
                    .Insert("Edge", new EdgeDto { ChildNodeId = schwab, ParentNodeId = Joe10Account.PortfolioId, Position = 1, Since = since }),
                cancellationToken);
            await tool.CommitTransactionsAsync(
                tenantId,
                [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(new CashMovementEvent { AccountId = schwab, TradeDate = since, Method = CashMethod.Ach, Items = [new ActivityItem(Joe10Account.DollarId, 250_000m, 250_000m)] }, Guid.NewGuid(), EventSource.Schwab, "schwab-deposit", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)] }],
                cancellationToken);

            // The Play Money account is the primary: it buys the Play Money listings; Schwab is left alone, and the dollar
            // listings are flagged, not traded.
            var tickers = new[] { "AAA", "BBB" };
            var proposals = await WaitForAsync(
                () => tool.GetOrdersAsync(tenantId, cancellationToken),
                found => found.Proposals.Any(proposal => proposal is { IsWaiting: false, Trades.Count: 2 } && proposal.AccountId == Joe10Account.AccountId));
            Assert.Equal(tickers.Select(ticker => Joe10Account.AssetIdOf(ticker, PlayMoney)).Order(), proposals.Proposals.Single(proposal => proposal.AccountId == Joe10Account.AccountId).Trades.Select(trade => trade.AssetId).Order());
            Assert.Empty(proposals.Proposals.Single(proposal => proposal.AccountId == schwab).Trades);
            var alert = await WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == "ModelTargetsUnreachable"),
                found => found is not null);
            Assert.Equal("USD: the primary broker holds no USD, so the model's USD securities aren't traded.", alert!.Detail);

            var generated = await tool.GenerateOrdersAsync(tenantId, cancellationToken);
            Assert.Equal((2, 2), (generated.Orders, generated.BrokerOrders));
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Count == 2 && found.Orders.All(order => order.Status == "Filled"));
            var holdings = await WaitForAsync(
                () => tool.GetHoldingsAsync(tenantId, cancellationToken),
                found => found.Holdings.Count(holding => holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 2);
            var play = holdings.Holdings.Where(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash).ToDictionary(holding => holding.AssetId, holding => holding.Quantity);
            Assert.All(holdings.Holdings.Where(holding => holding.AccountId == Joe10Account.AccountId), holding => Assert.Equal((PlayMoney, PlayMoney), (holding.QuoteCurrency, holding.Currency)));

            // Switched to Schwab, with the Play Money account still holding its shares: Schwab buys the dollar listings, and
            // the Play Money account is left alone (nothing of it is sold).
            var portfolio = (await tool.ListAsync<PortfolioDto>(tenantId, "Portfolio", cancellationToken)).Single(item => item.PortfolioId == Joe10Account.PortfolioId);
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, new PortfolioDto { PortfolioId = portfolio.PortfolioId, ModelId = portfolio.ModelId, BaseCurrency = portfolio.BaseCurrency, PrimaryAccountId = schwab, RowVersion = portfolio.RowVersion }), cancellationToken);
            proposals = await WaitForAsync(
                () => tool.GetOrdersAsync(tenantId, cancellationToken),
                found => found.Proposals.Any(proposal => proposal is { IsWaiting: false, Trades.Count: 2 } && proposal.AccountId == schwab));
            Assert.Equal(tickers.Select(Joe10Account.AssetIdOf).Order(), proposals.Proposals.Single(proposal => proposal.AccountId == schwab).Trades.Select(trade => trade.AssetId).Order());
            Assert.Empty(proposals.Proposals.Single(proposal => proposal.AccountId == Joe10Account.AccountId).Trades);

            generated = await tool.GenerateOrdersAsync(tenantId, cancellationToken);
            Assert.Equal((2, 2), (generated.Orders, generated.BrokerOrders));
            holdings = await WaitForAsync(
                () => tool.GetHoldingsAsync(tenantId, cancellationToken),
                found => found.Holdings.Count(holding => holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 4);
            Assert.All(holdings.Holdings.Where(holding => holding.AccountId == schwab), holding => Assert.Equal((CurrencyCode.UnitedStatesDollar, CurrencyCode.UnitedStatesDollar), (holding.QuoteCurrency, holding.Currency)));
            Assert.Equal(play, holdings.Holdings.Where(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash).ToDictionary(holding => holding.AssetId, holding => holding.Quantity));
        }

        [Fact]
        public async Task TwoAccountsInOneCurrencyTradeThroughThePrimaryAndTheOtherIsCounted()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With([.. Trading, "--Broker:SimulateSchwab=true"]);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);

            // Beside the Joe 10's Play Money account: a Schwab account with $250,000 (real money, at another broker) and a
            // read-only checking account with $25,000, all in the Joe 10 portfolio.
            var schwab = Guid.NewGuid();
            var schwabInstitution = Guid.NewGuid();
            var checking = Guid.NewGuid();
            var since = new DateOnly(2026, 11, 6);
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Institution", new InstitutionDto { InstitutionId = schwabInstitution, Name = "Charles Schwab", Source = EventSource.Schwab, SettlementAssetId = CurrencyAssets.UnitedStatesDollarId })
                    .Insert("Node", new NodeDto { NodeId = schwab, DisplayName = "Schwab", FullName = "Schwab individual", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = schwab, AccountType = AccountType.Brokerage, InstitutionId = schwabInstitution, ExternalAccountId = "6044-5517" })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Custodian, Code = "6044-5517", NodeId = schwab })
                    .Insert("Edge", new EdgeDto { ChildNodeId = schwab, ParentNodeId = Joe10Account.PortfolioId, Position = 1, Since = since })
                    .Insert("Node", new NodeDto { NodeId = checking, DisplayName = "Checking", FullName = "Checking", NodeStatus = NodeStatus.Active, NodeType = NodeType.Account })
                    .Insert("Account", new AccountDto { AccountId = checking, AccountType = AccountType.Deposit, InstitutionId = schwabInstitution, ExternalAccountId = "6044-0001", IsReadOnly = true })
                    .Insert("Edge", new EdgeDto { ChildNodeId = checking, ParentNodeId = Joe10Account.PortfolioId, Position = 2, Since = since }),
                cancellationToken);
            TransactionMessage Deposit(Guid accountId, decimal amount, string name) => new()
            {
                TransactionId = Guid.NewGuid(),
                Events = [EventMessages.From(new CashMovementEvent { AccountId = accountId, TradeDate = since, Method = CashMethod.Ach, Items = [new ActivityItem(Joe10Account.DollarId, amount, amount)] }, Guid.NewGuid(), EventSource.Schwab, name, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow)],
            };
            await tool.CommitTransactionsAsync(tenantId, [Deposit(schwab, 250_000m, "schwab-deposit"), Deposit(checking, 25_000m, "checking-balance")], cancellationToken);

            // model-rules.md rule 4: both brokerage accounts hold dollars, so the portfolio's primary brokerage account (the
            // Joe 10's Play Money account) trades them; Schwab is counted, not traded, like the read-only account.  The pool
            // is $1,275,000, half of it invested: within the primary's reach, so no alert.
            var proposals = await WaitForAsync(
                () => tool.GetOrdersAsync(tenantId, cancellationToken),
                found => found.Proposals.Count == 2 && found.Proposals.Any(proposal => proposal is { AccountId: var id, IsWaiting: false, Trades.Count: 2 } && id == Joe10Account.AccountId));
            Assert.Empty(proposals.Proposals.Single(proposal => proposal.AccountId == schwab).Trades);
            Assert.DoesNotContain(await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken), alert => alert.Rule is "ModelNotTrading" or "PortfolioTree" or "ModelTargetsUnreachable");

            // At the rebalance: one order per security, all of it for the primary, one market-on-close broker order each.
            var generated = await tool.GenerateOrdersAsync(tenantId, cancellationToken);
            Assert.Equal((2, 2), (generated.Orders, generated.BrokerOrders));
            var orders = (await tool.GetOrdersAsync(tenantId, cancellationToken)).Orders;
            Assert.All(orders.SelectMany(order => order.Legs.Single().Allocations), allocation => Assert.Equal(Joe10Account.AccountId, allocation.AccountId));
            var holdings = await WaitForAsync(
                () => tool.GetHoldingsAsync(tenantId, cancellationToken),
                found => found.Holdings.Count(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetType != AssetType.Cash && holding.Quantity > 0m) == 2);
            Assert.All((await tool.GetOrdersAsync(tenantId, cancellationToken)).Orders, order => Assert.Equal("Filled", order.Status));

            // A name taken out of the model is a weight of zero: the primary proposes to sell all of it.
            var bbb = Joe10Account.AssetIdOf("BBB");
            var weight = (await tool.ListAsync<WeightDto>(tenantId, "Weight", cancellationToken)).Single(item => item.AssetId == bbb);
            await tool.ApplyAsync(tenantId, new LedgerScript().Delete("Weight", new { weight.ModelId, weight.AssetId }, weight.RowVersion), cancellationToken);
            var held = holdings.Holdings.Single(holding => holding.AccountId == Joe10Account.AccountId && holding.AssetId == bbb).Quantity;
            await WaitForAsync(
                () => tool.GetOrdersAsync(tenantId, cancellationToken),
                found => found.Proposals.Any(proposal => proposal.AccountId == Joe10Account.AccountId && proposal.Trades.Any(trade => trade.AssetId == bbb && trade.Side == OrderSide.Sell && trade.Quantity == held)));

            // Without a primary, two accounts hold dollars and neither is chosen: nothing in dollars is traded, and the
            // portfolio asks the person to choose.
            var portfolio = (await tool.ListAsync<PortfolioDto>(tenantId, "Portfolio", cancellationToken)).Single(item => item.PortfolioId == Joe10Account.PortfolioId);
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, new PortfolioDto { PortfolioId = portfolio.PortfolioId, ModelId = portfolio.ModelId, BaseCurrency = portfolio.BaseCurrency, PrimaryAccountId = null, RowVersion = portfolio.RowVersion }), cancellationToken);
            var alert = await WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == "ModelTargetsUnreachable"),
                found => found is not null);
            Assert.Equal("USD: the portfolio has more than one brokerage account; choose its primary broker to trade USD.", alert!.Detail);
            Assert.All((await tool.GetOrdersAsync(tenantId, cancellationToken)).Proposals, proposal => Assert.Empty(proposal.Trades));
        }

        [Fact]
        public async Task TwoTenantsWithTheSameKeysAreSeparateOrdersAtTheBroker()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var state = ReadState();
            var (orderId, brokerOrderId) = (Guid.NewGuid(), Guid.NewGuid());
            var tenants = new[] { (TenantId: Guid.NewGuid(), Quantity: 10m), (TenantId: Guid.NewGuid(), Quantity: 20m) };
            foreach (var (tenantId, _) in tenants)
            {
                await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
                await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            }

            await Task.Delay(1_000, cancellationToken);   // the simulated feed prices AAA

            // The same order, allocation and broker order keys in both tenants (tenants share nothing), for different quantities.
            var now = DateTimeOffset.UtcNow;
            foreach (var (tenantId, quantity) in tenants)
            {
                await tool.ApplyAsync(tenantId, ManualOrder(orderId, quantity, brokerOrders: [(brokerOrderId, quantity, OrderType.Market, null)]), cancellationToken);
            }

            // Each fills for its own quantity: the broker saw two orders, not one sent twice.
            foreach (var (tenantId, quantity) in tenants)
            {
                var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.Status == "Filled");
                Assert.Equal(quantity, orders.Orders.Single().Legs.Single().Filled);
            }

            Assert.NotEqual(BrokerOrderRequest.ClientOrderIdFor(tenants[0].TenantId, brokerOrderId), BrokerOrderRequest.ClientOrderIdFor(tenants[1].TenantId, brokerOrderId));
        }

        [Fact]
        public async Task AnOpenOrderCanBeCancelled()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);

            await Task.Delay(1_000, cancellationToken);   // the simulated feed prices AAA, so the simulated broker accepts orders for it

            // A limit far below the market: accepted, never filled.
            var (orderId, brokerOrderId) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(orderId, 10m, brokerOrders: [(brokerOrderId, 10m, OrderType.Limit, 0.01m)]), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.BrokerOrders.Single().Status == "Working");

            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(new CancelRequestedEvent { OrderId = orderId, BrokerOrderId = brokerOrderId }, Guid.NewGuid(), EventSource.Operator, $"cancel-{brokerOrderId:N}", DateTimeOffset.UtcNow, correlationId: orderId), cancellationToken);
            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.Single().BrokerOrders.Single().Status == "Cancelled");
            var order = orders.Orders.Single();
            Assert.Equal(("New", 0m, 10m), (order.Status, order.Legs.Single().Placed, order.Legs.Single().Unplaced));   // back to unplaced: nothing filled, nothing working
        }

        [Fact]
        public async Task AnOrderTheBrokerAlreadyHasIsRecordedNotSentAgain()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var broker = new RememberingBroker();
            await using var server = ServerFixture.With(Trading, services => services.AddSingleton<IBroker>(broker));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state, EventSource.Schwab), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);

            // As after a restart: the broker filled the order, and our ledger never heard back.
            var (orderId, known, fresh) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
            broker.Already[known] = [new BrokerReport("schwab-1", ExecutionReportType.Accepted, null, null, null, DateTimeOffset.UtcNow, null), new BrokerReport("schwab-2", ExecutionReportType.Fill, 10m, 120m, 0.5m, DateTimeOffset.UtcNow, null)];
            await tool.ApplyAsync(tenantId, ManualOrder(orderId, 20m, brokerOrders: [(known, 10m, OrderType.Market, null), (fresh, 10m, OrderType.Market, null)]), cancellationToken);

            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.Status == "Filled");
            Assert.Equal([fresh], broker.Placed);   // the order the broker had was recorded, not sent again
            Assert.Equal((20m, 1m), (orders.Orders.Single().Legs.Single().Filled, orders.Orders.Single().Fees));
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Any(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA") && holding.Quantity == 20m));
            Assert.Equal(2_401m, holdings.Holdings.Single(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA")).CostBasis);   // 10 at $120 and 10 at $120, plus $1 in fees
        }

        [Fact]
        public async Task AReplacedOrderStopsWorkingAndItsReplacementTrades()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            var (tool, tenantId) = await PricedTenantAsync(server, cancellationToken);

            // A limit far below the market works; replaced by a market order for less, it is cancelled and the new one fills.
            var (original, replacement) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(original, 10m, brokerOrders: [(Guid.NewGuid(), 10m, OrderType.Limit, 0.01m)]), cancellationToken);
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
            await using var server = ServerFixture.With(Trading);
            var (tool, tenantId) = await PricedTenantAsync(server, cancellationToken);

            // One cancels other: a market order and a limit far below; the market order fills, so the limit is cancelled.
            var (market, resting) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(resting, 5m, brokerOrders: [(Guid.NewGuid(), 5m, OrderType.Limit, 0.01m)]), cancellationToken);
            await tool.ApplyAsync(tenantId, ManualOrder(market, 5m, link: new OrderLink(OrderLinkType.OneCancelsOther, [resting]), brokerOrders: [(Guid.NewGuid(), 5m, OrderType.Market, null)]), cancellationToken);

            // The cancellation and the fill arrive in separate rules cycles: wait for both, then check them.
            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found =>
                found.Orders.SingleOrDefault(order => order.OrderId == resting)?.BrokerOrders.Single().Status == "Cancelled" &&
                found.Orders.SingleOrDefault(order => order.OrderId == market)?.Status == "Filled");
            Assert.Equal("Filled", orders.Orders.Single(order => order.OrderId == market).Status);

            // One triggers other: the child is held while its trigger (a limit far below) works, and is never sent.
            var (trigger, child) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, ManualOrder(child, 3m, brokerOrders: [(Guid.NewGuid(), 3m, OrderType.Market, null)]), cancellationToken);
            await tool.ApplyAsync(tenantId, ManualOrder(trigger, 3m, link: new OrderLink(OrderLinkType.OneTriggersOther, [child]), brokerOrders: [(Guid.NewGuid(), 3m, OrderType.Limit, 0.01m)]), cancellationToken);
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
            await tool.ApplyAsync(tenantId, ManualOrder(child2, 2m, brokerOrders: [(Guid.NewGuid(), 2m, OrderType.Market, null)]), cancellationToken);
            await tool.ApplyAsync(tenantId, ManualOrder(trigger2, 2m, link: new OrderLink(OrderLinkType.OneTriggersOther, [child2]), brokerOrders: [(Guid.NewGuid(), 2m, OrderType.Market, null)]), cancellationToken);
            await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault(order => order.OrderId == child2)?.Status == "Filled");
        }

        [Fact]
        public async Task AnOrderWithTwoLegsTradesBoth()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(Trading);
            var (tool, tenantId) = await PricedTenantAsync(server, cancellationToken);

            // Buy 100 AAA and 50 BBB, in one order and one broker order: each leg fills at its own price, the fees on the first.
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

            var orders = await WaitForAsync(() => tool.GetOrdersAsync(tenantId, cancellationToken), found => found.Orders.SingleOrDefault()?.Status == "Filled");
            Assert.Equal([(1, 100m), (2, 50m)], orders.Orders.Single().BrokerOrders.Single().Legs.Select(leg => (leg.LegId, leg.Filled)));
            var holdings = await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Count == 3);
            Assert.Equal((100m, 50m), (holdings.Holdings.Single(holding => holding.AssetId == aaa).Quantity, holdings.Holdings.Single(holding => holding.AssetId == bbb).Quantity));
        }

        internal static async Task<int> OrderCountAsync(LedgerApiClient tool, Guid tenantId, CancellationToken cancellationToken) =>
            (await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken)).Count(row => row.EventType is EventType.OrderPlaced or EventType.OrderReplaced);

        internal static async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> condition)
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

                Assert.True(DateTimeOffset.UtcNow < deadline, "The server did not get there within 20 seconds.");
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
        /// <summary>Sets the Joe 10 portfolio's reserve asset (founder, December 8: the portfolio's setting).</summary>
        private static async Task SetReserveAsync(LedgerApiClient tool, Guid tenantId, Guid? reserve, CancellationToken cancellationToken)
        {
            var portfolio = await tool.GetAsync<PortfolioDto>(tenantId, "Portfolio", Joe10Account.PortfolioId.ToString(), cancellationToken);
            portfolio.ReserveAssetId = reserve;
            await tool.ApplyAsync(tenantId, new LedgerScript().Update("Portfolio", new { portfolio.PortfolioId }, portfolio), cancellationToken);
        }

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

        /// <summary>
        /// A Joe 10 tenant with its deposit, once the simulated feed has priced its assets (so the simulated broker accepts).
        /// </summary>
        private static async Task<(LedgerApiClient Tool, Guid TenantId)> PricedTenantAsync(ServerFixture server, CancellationToken cancellationToken)
        {
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            var state = ReadState();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(state), cancellationToken);
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);
            await WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Accounts.Count > 0);
            await Task.Delay(1_000, cancellationToken);
            return (tool, tenantId);
        }

        /// <summary>
        /// A broker that already has some orders (as after a restart) and fills anything new at $120, $0.50 in fees.
        /// </summary>
        private sealed class RememberingBroker : IBroker
        {
            public ConcurrentDictionary<Guid, IReadOnlyList<BrokerReport>> Already { get; } = new ConcurrentDictionary<Guid, IReadOnlyList<BrokerReport>>();

            public List<Guid> Placed { get; } = new List<Guid>();

            public EventSource Source => EventSource.Schwab;

            public Task<IReadOnlyList<BrokerReport>> PlaceAsync(BrokerOrderRequest order, CancellationToken cancellationToken)
            {
                lock (this.Placed)
                {
                    this.Placed.Add(order.BrokerOrderId);
                }

                var reports = new[] { new BrokerReport($"new-{order.BrokerOrderId:N}-0", ExecutionReportType.Accepted, null, null, null, DateTimeOffset.UtcNow, null), new BrokerReport($"new-{order.BrokerOrderId:N}-1", ExecutionReportType.Fill, order.Legs.Single().Quantity, 120m, 0.5m, DateTimeOffset.UtcNow, null) };
                this.Already[order.BrokerOrderId] = reports;
                return Task.FromResult<IReadOnlyList<BrokerReport>>(reports);
            }

            public Task<IReadOnlyList<BrokerReport>> CancelAsync(BrokerOrderRequest order, CancellationToken cancellationToken) => this.GetReportsAsync(order, cancellationToken);

            public Task<IReadOnlyList<BrokerReport>> GetReportsAsync(BrokerOrderRequest order, CancellationToken cancellationToken) =>
                Task.FromResult(this.Already.TryGetValue(order.BrokerOrderId, out var reports) ? reports : (IReadOnlyList<BrokerReport>)Array.Empty<BrokerReport>());
        }
    }
}
