// <copyright file="CustomerWriteTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Linq;
    using System.Net;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using Xunit;

    /// <summary>
    /// What a signed-in person may write that ends in the event log: never an event itself (a fill, a position), by any
    /// route, but a Play Money account's opening balance and holdings, and the clearing of a trade that failed, each by a
    /// request of its own.
    /// </summary>
    public sealed class CustomerWriteTests : IClassFixture<ServerFixture>
    {
        private const string PlayMoney = CurrencyCode.PlayMoney;

        private static readonly Guid Aaa = Joe10Account.AssetIdOf("AAA", PlayMoney);

        private readonly ServerFixture server;

        public CustomerWriteTests(ServerFixture server)
        {
            this.server = server;
        }

        [Fact]
        public async Task APersonNeverWritesAnEventByAnyRoute()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (tool, person, tenantId, _) = await TenantAsync(this.server, EventSource.Simulator, PlayMoney, cancellationToken);
            var forged = new ExecutionReportedEvent { OrderId = Guid.NewGuid(), BrokerOrderId = Guid.NewGuid(), ReportTime = DateTimeOffset.UtcNow, ExecutionId = "forged", LegId = 1, Quantity = 1_000m, Price = 1m };
            var deposit = Joe10Account.Opening(OrderRoutingTests.ReadState(), 1_000m, PlayMoney).Single();
            LedgerScript Forge(LedgerScript script) => script.AppendEvent(forged, Guid.NewGuid(), EventSource.Schwab, "forged", DateTimeOffset.UtcNow);

            // The batch, alone or behind a change the person may make (then neither is made); the events endpoint, as one
            // transaction and as a stream; and the Event table's own route.
            await RefusedAsync(HttpStatusCode.Forbidden, () => person.ApplyAsync(tenantId, Forge(new LedgerScript()), cancellationToken));
            await RefusedAsync(HttpStatusCode.Forbidden, () => person.ApplyAsync(tenantId, Forge(Restrict("BBB")), cancellationToken));
            await RefusedAsync(HttpStatusCode.Forbidden, () => person.SendTransactionAsync(tenantId, deposit, cancellationToken));
            await RefusedAsync(HttpStatusCode.Forbidden, () => person.SendTransactionsAsync(tenantId, [deposit], cancellationToken));
            var row = new EventDto { EventId = Guid.NewGuid(), EventType = EventType.ExecutionReported, SchemaVersion = EventCodec.CurrentVersion, Source = EventSource.Schwab, SourceId = "forged", EffectiveTime = DateTimeOffset.UtcNow, EnteredTime = DateTimeOffset.UtcNow, Payload = EventCodec.Encode(forged) };
            await RefusedAsync(HttpStatusCode.Forbidden, () => person.InsertAsync(tenantId, "Event", row, cancellationToken));

            Assert.Empty(await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken));
            Assert.Empty(await tool.ListAsync<RestrictionDto>(tenantId, "Restriction", cancellationToken));

            // The person's own settings still go by the batch, and a tool still writes events.
            await person.ApplyAsync(tenantId, Restrict("BBB"), cancellationToken);
            Assert.Equal(TransactionStatus.Committed, (await tool.SendTransactionAsync(tenantId, deposit, cancellationToken)).Status);

            // In a tenant that isn't theirs, every route says there is no such tenant.
            var another = Guid.NewGuid();
            await tool.ApplyAsync(another, Joe10Account.Reference(OrderRoutingTests.ReadState(), currency: PlayMoney), cancellationToken);
            await RefusedAsync(HttpStatusCode.NotFound, () => person.ApplyAsync(another, Forge(new LedgerScript()), cancellationToken));
            await RefusedAsync(HttpStatusCode.NotFound, () => person.SendTransactionAsync(another, deposit, cancellationToken));
            await RefusedAsync(HttpStatusCode.NotFound, () => person.EnterOpeningBalanceAsync(another, Joe10Account.AccountId, new(Guid.NewGuid(), 1m), cancellationToken));
            await RefusedAsync(HttpStatusCode.NotFound, () => person.EnterHoldingsAsync(another, Joe10Account.AccountId, new(Guid.NewGuid(), [], 1m), cancellationToken));
            await RefusedAsync(HttpStatusCode.NotFound, () => person.ClearFailedTradeAsync(another, Guid.NewGuid(), cancellationToken));
        }

        [Fact]
        public async Task APlayMoneyAccountOpensOnceAndHoldsWhatItsOwnerEnters()
        {
            // What the owner enters goes to the Play Money Brokerage, and comes back as its records.
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m));
            await using var entering = ServerFixture.With(["--Services:StartOn=rules"], services => brokerage.AddTo(services));
            await entering.InitializeAsync();
            var (tool, person, tenantId, _) = await TenantAsync(entering, EventSource.Simulator, PlayMoney, cancellationToken);
            var account = Joe10Account.AccountId;

            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterOpeningBalanceAsync(tenantId, account, new(Guid.NewGuid(), -1m), cancellationToken));
            var opening = new OpeningBalanceRequest(Guid.NewGuid(), 10_000m);
            Assert.Equal(TransactionStatus.Committed, (await person.EnterOpeningBalanceAsync(tenantId, account, opening, cancellationToken)).Status);
            Assert.Equal(TransactionStatus.AlreadyCommitted, (await person.EnterOpeningBalanceAsync(tenantId, account, opening, cancellationToken)).Status);
            await RefusedAsync(HttpStatusCode.Conflict, () => person.EnterOpeningBalanceAsync(tenantId, account, new(Guid.NewGuid(), 10_000m), cancellationToken));

            // One change straight after another, without waiting for the rules: each is measured from the one before it.
            var first = new HoldingsChangeRequest(Guid.NewGuid(), [new(Aaa, 100m)], 12_000m);
            await person.EnterHoldingsAsync(tenantId, account, first, cancellationToken);
            await person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, 150m)]), cancellationToken);
            Assert.Equal(TransactionStatus.AlreadyCommitted, (await person.EnterHoldingsAsync(tenantId, account, first, cancellationToken)).Status);   // sent again, late: it doesn't go back to 100
            var holdings = await OrderRoutingTests.WaitForAsync(() => tool.GetHoldingsAsync(tenantId, cancellationToken), found => found.Holdings.Any(holding => holding.AssetId == Aaa && holding.Quantity == 150m));
            Assert.Equal(12_000m, holdings.Holdings.Single(holding => holding.AssetType == AssetType.Cash).Quantity);   // left out of the second change, it stays

            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, -1m)]), cancellationToken));
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [], -1m), cancellationToken));
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Guid.NewGuid(), 1m)]), cancellationToken));
            await RefusedAsync(HttpStatusCode.NotFound, () => person.EnterHoldingsAsync(tenantId, Guid.NewGuid(), new(Guid.NewGuid(), [], 1m), cancellationToken));

            // The Brokerage holds what the ledger shows.
            var connection = await brokerage.Book.OpenCustomerAsync(tenantId.ToString("N"), cancellationToken);
            var state = await brokerage.Book.GetAccountStateAsync(connection, new TangentAtlas.Brokers.BrokerAccountId(Joe10Account.ExternalAccountNumber), cancellationToken);
            Assert.Equal((12_000m, 150m), (state.Cash, state.Positions.Single(position => position.SecurityId == "AAA").Quantity));
        }

        [Fact]
        public async Task OnlyWhatTheBrokerOffersIsAddedByHand()
        {
            // The list is loaded, without BBB: the Play Money Brokerage doesn't offer it.
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m));
            var list = new server::AtlasLedger.Server.Market.SecurityList();
            list.Replace([new("AAA", "Triple A Corporation", AssetType.Equity, "NYSE", "USD")], DateTimeOffset.UnixEpoch);
            await using var entering = ServerFixture.With(["--Services:StartOn=rules"], services =>
            {
                brokerage.AddTo(services);
                services.AddSingleton(list);
            });
            await entering.InitializeAsync();
            var (_, person, tenantId, _) = await TenantAsync(entering, EventSource.Simulator, PlayMoney, cancellationToken);
            var account = Joe10Account.AccountId;

            Assert.Equal(TransactionStatus.Committed, (await person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, 100m)], 1_000m), cancellationToken)).Status);
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Joe10Account.AssetIdOf("BBB", PlayMoney), 1m)]), cancellationToken));

            // No longer offered: what is held is still changed and sold, as any holding is.
            list.Replace([new("CCC", "Triple C Corporation", AssetType.Equity, "NYSE", "USD")], DateTimeOffset.UnixEpoch);
            Assert.Equal(TransactionStatus.Committed, (await person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, 50m)]), cancellationToken)).Status);
            Assert.Equal(TransactionStatus.Committed, (await person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, 0m)]), cancellationToken)).Status);
        }

        [Fact]
        public async Task APlayMoneyBrokerageAccountIsntEnteredWithoutTheBrokerage()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (_, person, tenantId, _) = await TenantAsync(this.server, EventSource.Simulator, PlayMoney, cancellationToken);
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterOpeningBalanceAsync(tenantId, Joe10Account.AccountId, new(Guid.NewGuid(), 10_000m), cancellationToken));
        }

        [Fact]
        public async Task ABrokersAccountIsNeverEnteredByHandEvenMovedToThePlayMoneyBroker()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var (tool, person, tenantId, _) = await TenantAsync(this.server, EventSource.Schwab, PlayMoney, cancellationToken);
            var account = Joe10Account.AccountId;
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterOpeningBalanceAsync(tenantId, account, new(Guid.NewGuid(), 10_000m), cancellationToken));
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, 100m)]), cancellationToken));

            // The broker's own records are in the log; its institution relabelled as Play Money doesn't open it.
            var movement = new CashMovementEvent { AccountId = account, TradeDate = new DateOnly(2026, 11, 6), Method = CashMethod.Ach, Items = [new ActivityItem(CurrencyAssets.PlayMoneyId, 5_000m, 5_000m)] };
            await tool.ApplyAsync(tenantId, new LedgerScript().AppendEvent(movement, Guid.NewGuid(), EventSource.Schwab, "schwab-deposit", DateTimeOffset.UtcNow), cancellationToken);
            var institution = (await tool.ListAsync<InstitutionDto>(tenantId, "Institution", cancellationToken)).Single();
            institution.Source = EventSource.Simulator;
            await person.ApplyAsync(tenantId, new LedgerScript().Update("Institution", new { institution.InstitutionId }, institution), cancellationToken);
            await RefusedAsync(HttpStatusCode.UnprocessableEntity, () => person.EnterHoldingsAsync(tenantId, account, new(Guid.NewGuid(), [new(Aaa, 100m)]), cancellationToken));
            Assert.Single(await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken));
        }

        [Fact]
        public async Task APersonClearsATradeTheBrokerRejected()
        {
            var cancellationToken = TestContext.Current.CancellationToken;

            // A broker on Schwab's path that holds the account but none of its cash, so it refuses every buy (its preview says
            // why), as a real broker would.
            var brokerage = new TestBrokerage(new TradingWindowClock(), ("AAA", 100m), ("BBB", 100m));
            await using var trading = ServerFixture.With(
                ["--Services:StartOn=rules,market-feed,broker,trading", "--MarketFeed:TickInterval=00:00:00.100", "--Broker:PollInterval=00:00:00.100"],
                services => brokerage.AddTo(services, EventSource.Schwab));
            await trading.InitializeAsync();
            var (tool, person, tenantId, userId) = await TenantAsync(trading, EventSource.Schwab, CurrencyCode.UnitedStatesDollar, cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 0m);
            var state = OrderRoutingTests.ReadState();
            await tool.CommitTransactionsAsync(tenantId, Joe10Account.Opening(state, 1_000_000m), cancellationToken);

            // The prices, at once, as the broker quotes them (the market feed isn't waited for).
            var partition = trading.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().FindPartition(tenantId)!;
            var now = trading.Services.GetRequiredService<TimeProvider>().GetUtcNow();
            foreach (var ticker in new[] { "AAA", "BBB" })
            {
                partition.PublishPrice(new server::AtlasLedger.Model.Primary.Price { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = CurrencyCode.UnitedStatesDollar, Last = 100m, AsOf = now });
            }

            await tool.ApplyAsync(tenantId, Joe10Account.Weights(state), cancellationToken);
            var failed = await OrderRoutingTests.WaitForAsync(
                () => tool.ListAsync<TradeAllocationDto>(tenantId, "TradeAllocation", cancellationToken),
                found => found.Count == 2 && found.All(trade => trade.Status == TradeAllocationStatus.Failed));

            // Cleared, the one goes and the other stays; cleared again, nothing more is written.
            var trade = failed[0].TradeAllocationId;
            await person.ClearFailedTradeAsync(tenantId, trade, cancellationToken);
            await person.ClearFailedTradeAsync(tenantId, trade, cancellationToken);
            var left = await OrderRoutingTests.WaitForAsync(() => tool.ListAsync<TradeAllocationDto>(tenantId, "TradeAllocation", cancellationToken), found => found.Count == 1);
            Assert.Equal(failed[1].TradeAllocationId, left.Single().TradeAllocationId);

            // The server says who; a tool's clear is the operator's.
            await tool.ClearFailedTradeAsync(tenantId, failed[1].TradeAllocationId, cancellationToken);
            var clears = (await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken)).Where(row => row.EventType == EventType.AllocationCleared).ToArray();
            Assert.Equal([EventSource.Customer, EventSource.Operator], clears.Select(row => row.Source).Order().Reverse().ToArray());
            Assert.Contains(userId.ToString(), clears.Single(row => row.Source == EventSource.Customer).Payload, StringComparison.OrdinalIgnoreCase);
            await RefusedAsync(HttpStatusCode.NotFound, () => person.ClearFailedTradeAsync(tenantId, Guid.NewGuid(), cancellationToken));
        }

        private static LedgerScript Restrict(string ticker) => new LedgerScript().Insert("Restriction", new RestrictionDto { PortfolioId = Joe10Account.PortfolioId, Scheme = SymbolScheme.Ticker, Code = ticker });

        private static async Task RefusedAsync(HttpStatusCode expected, Func<Task> write) =>
            Assert.Equal(expected, (await Assert.ThrowsAsync<LedgerApiException>(write)).StatusCode);

        /// <summary>The Joe 10's household, with the development person as its user.</summary>
        private static async Task<(LedgerApiClient Tool, LedgerApiClient Person, Guid TenantId, Guid UserId)> TenantAsync(ServerFixture server, EventSource broker, string currency, CancellationToken cancellationToken)
        {
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var (tenantId, userId) = (Guid.NewGuid(), Guid.NewGuid());
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState(), broker, currency), cancellationToken);
            await tool.ApplyAsync(tenantId, new LedgerScript().Insert("User", new UserDto { UserId = userId, IdentityIssuer = DevelopmentCallers.Issuer, IdentitySubject = DevelopmentCallers.AdvisorSubject }), cancellationToken);
            return (tool, new LedgerApiClient(server.HttpClient, DevelopmentCallers.Advisor), tenantId, userId);
        }
    }
}
