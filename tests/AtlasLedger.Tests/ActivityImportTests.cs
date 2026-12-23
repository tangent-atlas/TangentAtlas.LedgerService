// <copyright file="ActivityImportTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Brokers;
    using server::AtlasLedger.Server.Trading;
    using TangentAtlas.Brokers;
    using Xunit;

    /// <summary>
    /// An account's records at its broker come into the log (broker design §8): deposits, dividends, splits and the
    /// customer's own trades, each once.  After the close, the broker's positions and cash are compared with the log's, and a
    /// difference is an alert.
    /// </summary>
    public sealed class ActivityImportTests
    {
        [Fact]
        public async Task TheBrokersRecordsComeIntoTheLogOnce()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m), ("BBB", 50m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,broker", "--Broker:PollInterval=00:00:00.100"], services => brokerage.AddTo(services));
            var (tool, tenantId) = await HouseholdAsync(server, cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 10_000m, ("AAA", 100m));
            await OrderRoutingTests.FundedAsync(tool, tenantId, 10_000m, cancellationToken);

            // The customer's own trade, made at the broker and not through the ledger; then a dividend and a two-for-one split.
            var connection = await brokerage.Book.OpenCustomerAsync(tenantId.ToString("N"), cancellationToken);
            var account = new BrokerAccountId(Joe10Account.ExternalAccountNumber);
            var previews = await brokerage.Book.PreviewAsync(connection, account, [new BrokerOrderRequest("by-the-customer", "BBB", BrokerSide.Buy, 20m, BrokerOrderType.Market)], cancellationToken);
            await brokerage.Book.PlaceAsync(connection, account, previews, cancellationToken);
            brokerage.Book.PayDividend("AAA", 0.50m);
            brokerage.Book.Split("AAA", 2m);

            var holdings = await OrderRoutingTests.WaitForAsync(
                () => tool.GetHoldingsAsync(tenantId, cancellationToken),
                found => found.Holdings.Any(holding => holding.AssetId == Joe10Account.AssetIdOf("AAA") && holding.Quantity == 200m) && found.Holdings.Any(holding => holding.AssetId == Joe10Account.AssetIdOf("BBB") && holding.Quantity == 20m));
            Assert.Equal(10_000m - 1_000m + 50m, holdings.Holdings.Single(holding => holding.AssetType == AssetType.Cash).Quantity);
            var events = await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken);
            var imported = events.Where(row => row.SourceId.StartsWith("transaction:", StringComparison.Ordinal)).ToArray();
            Assert.All(imported, row => Assert.Equal(EventSource.Simulator, row.Source));
            Assert.Equal(
                new[] { EventType.CashMovement, EventType.Income, EventType.ReceiveAndDeliver, EventType.ReceiveAndDeliver, EventType.Trade }.Order(),
                imported.Select(row => row.EventType).Order());

            // Read again and again, each is recorded once.
            await Task.Delay(1_000, cancellationToken);
            Assert.Equal(imported.Length, (await tool.ListAsync<EventDto>(tenantId, "Event", cancellationToken)).Count(row => row.SourceId.StartsWith("transaction:", StringComparison.Ordinal)));
        }

        [Fact]
        public async Task AfterTheCloseADifferenceFromTheBrokerIsAnAlertUntilTheyAgree()
        {
            // The comparison is moved to the morning, so it runs while the test does.
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m));
            await using var server = ServerFixture.With(["--Services:StartOn=rules,broker", "--Broker:PollInterval=00:00:00.100", "--Broker:ImportInterval=00:00:00.200", "--Broker:ComparisonTime=-08:00:00"], services => brokerage.AddTo(services));
            var (tool, tenantId) = await HouseholdAsync(server, cancellationToken);

            // A deposit the broker never had, written straight into the log.
            var now = DateTimeOffset.UtcNow;
            var deposit = new CashMovementEvent { AccountId = Joe10Account.AccountId, TradeDate = DateOnly.FromDateTime(now.UtcDateTime), Method = CashMethod.Ach, Items = [new ActivityItem(Joe10Account.DollarId, 500m, 500m)] };
            await tool.CommitTransactionsAsync(tenantId, [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(deposit, Guid.NewGuid(), EventSource.Operator, "not-at-the-broker", now, now)] }], cancellationToken);
            await brokerage.OpenAsync(tenantId, Joe10Account.ExternalAccountNumber, 10_000m);

            var alert = await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == BreachRules.Named(BreachRules.BrokerDisagrees, Joe10Account.AccountId)),
                found => found is not null);
            Assert.Equal((Joe10Account.AccountId, AlertSeverity.Error), (alert!.NodeId, alert.Severity));
            Assert.StartsWith("Cash: the broker has ", alert.Detail, StringComparison.Ordinal);

            // Put right the same day, to within a fraction of a cent: the alert goes at the next pass, not the next market day.
            var correction = deposit with { Items = [new ActivityItem(Joe10Account.DollarId, -499.996m, -499.996m)] };
            await tool.CommitTransactionsAsync(tenantId, [new TransactionMessage { TransactionId = Guid.NewGuid(), Events = [EventMessages.From(correction, Guid.NewGuid(), EventSource.Operator, "put-right", now, now)] }], cancellationToken);
            await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).Any(item => item.Rule == alert.Rule),
                shown => !shown);
        }

        /// <summary>
        /// A broker that doesn't answer for quotes is an error on each account there, and the error goes when the broker answers
        /// again (founder, December 17): a healthy broker shows nothing.
        /// </summary>
        /// <returns>A task.</returns>
        [Fact]
        public async Task ABrokerThatDoesntAnswerIsAnErrorUntilItDoes()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var brokerage = new TestBrokerage(new MarketHoursClock(), ("AAA", 100m), ("BBB", 50m));
            var down = true;
            await using var server = ServerFixture.With(
                ["--Services:StartOn=rules,market-feed", "--MarketFeed:TickInterval=00:00:00.100", "--MarketFeed:UnreachableAfter=00:00:00"],
                services =>
                {
                    services.AddSingleton(brokerage.Clock);
                    services.AddSingleton<IBrokerRoute>(new PlayMoneyRoute(_ => down ? Task.FromException<IBroker>(new System.Net.Http.HttpRequestException("The Brokerage is down.")) : Task.FromResult<IBroker>(brokerage.Book)));
                });
            var (tool, tenantId) = await HouseholdAsync(server, cancellationToken);
            var rule = BreachRules.Named(BreachRules.BrokerUnreachable, Joe10Account.AccountId);

            var alert = await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).FirstOrDefault(item => item.Rule == rule),
                found => found is not null);
            Assert.Equal((Joe10Account.AccountId, AlertSeverity.Error), (alert!.NodeId, alert.Severity));

            down = false;
            await OrderRoutingTests.WaitForAsync(
                async () => (await tool.ListAsync<AlertDto>(tenantId, "Alert", cancellationToken)).Any(item => item.Rule == rule),
                shown => !shown);
        }

        private static async Task<(LedgerApiClient Tool, Guid TenantId)> HouseholdAsync(ServerFixture server, CancellationToken cancellationToken)
        {
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState()), cancellationToken);
            return (tool, tenantId);
        }
    }
}
