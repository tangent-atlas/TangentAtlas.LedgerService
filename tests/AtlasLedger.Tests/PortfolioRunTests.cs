// <copyright file="PortfolioRunTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Configuration;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Model;
    using server::AtlasLedger.Model.Primary;
    using server::AtlasLedger.Server.Brokers;
    using server::AtlasLedger.Server.Orders;
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// The run (state-machine design §15): each broker's run and cutoff, one decision per portfolio and currency a day, stored
    /// with its orders; the stored allocations kept in line with their orders (filled ones deleted, failures kept until
    /// cleared); and a close missed past the cutoff.
    /// </summary>
    public sealed class PortfolioRunTests
    {
        private static readonly Guid PortfolioId = Guid.NewGuid();

        private static readonly Guid AccountId = Guid.NewGuid();

        private static readonly Guid InstitutionId = Guid.NewGuid();

        private static readonly Guid Cash = Guid.NewGuid();

        private static readonly Guid Aaa = Guid.NewGuid();

        private static readonly Guid Bbb = Guid.NewGuid();

        private static readonly DateOnly Day = new(2026, 12, 9);   // a Wednesday: the close is 4 pm New York, 21:00 UTC

        private static readonly DateTimeOffset Close = new(2026, 12, 9, 21, 0, 0, TimeSpan.Zero);

        [Fact]
        public void EachBrokerRunsAndCutsOffByItsOwnSchedule()
        {
            var schedule = Schedule();

            // Schwab (the default): 3:45 pm to the close.
            Assert.Equal(TradingSchedule.Phase.Closed, schedule.PhaseOf(EventSource.Schwab, Close.AddMinutes(-16)).Phase);
            Assert.Equal((TradingSchedule.Phase.Open, Day), schedule.PhaseOf(EventSource.Schwab, Close.AddMinutes(-15)));
            Assert.Equal(TradingSchedule.Phase.PastCutoff, schedule.PhaseOf(EventSource.Schwab, Close).Phase);

            // Play Money: 4:45 pm on the day's prices, to 8 pm; still that market day.
            Assert.Equal(TradingSchedule.Phase.Closed, schedule.PhaseOf(EventSource.Simulator, Close.AddMinutes(30)).Phase);
            Assert.Equal((TradingSchedule.Phase.Open, Day), schedule.PhaseOf(EventSource.Simulator, Close.AddMinutes(45)));
            Assert.Equal((TradingSchedule.Phase.PastCutoff, Day), schedule.PhaseOf(EventSource.Simulator, Close.AddHours(4)));

            // No market on a Saturday; the rules are woken at the next run or cutoff of any broker.
            Assert.Equal(TradingSchedule.Phase.Closed, schedule.PhaseOf(EventSource.Simulator, Close.AddDays(3).AddHours(1)).Phase);
            Assert.Equal(Close.AddMinutes(-15), schedule.NextChange(Close.AddHours(-2)));
            Assert.Equal(Close, schedule.NextChange(Close.AddMinutes(-10)));
            Assert.Equal(Close.AddMinutes(45), schedule.NextChange(Close.AddMinutes(1)));
            Assert.Equal(Close.AddHours(4), schedule.NextChange(Close.AddHours(1)));
        }

        [Fact]
        public void TheSchedulesAreSettings()
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Broker:Schedules:Simulator:Run"] = "00:45:00", ["Broker:Schedules:Simulator:Cutoff"] = "04:00:00" })
                .Build();
            var options = new BrokerOptions();
            configuration.GetSection(BrokerOptions.SectionName).Bind(options);
            Assert.Equal(TimeSpan.FromMinutes(45), options.Schedules["Simulator"].Run);
            Assert.Equal((TradingSchedule.Phase.Open, Day), new TradingSchedule(Options.Create(options)).PhaseOf(EventSource.Simulator, Close.AddMinutes(50)));
        }

        [Fact]
        public void InTheWindowThePortfolioDecidesOnceWithItsOrders()
        {
            var facts = Facts(allocations: [Buy(Aaa, 10m), Sell(Bbb, 4m)]);
            var changes = PortfolioRuns.Of(Close.AddMinutes(-10), true, Schedule(), facts);

            Assert.Equal(PortfolioRunOutcome.Decided, changes.Runs.Single().Run.Outcome);
            Assert.Equal(2, changes.Inserted.Count);
            var bought = changes.Inserted.Single(item => item.Allocation.AssetId == Aaa).Allocation;
            Assert.Equal((10m, 0m, 100m, TradeAllocationStatus.Open, Day, OrderSide.Buy), (bought.Quantity, bought.Filled, bought.Price, bought.Status, bought.TradingDay, bought.Side));
            Assert.Equal(new OrderKey(AccountId, Aaa, OrderSide.Buy).OrderIdOn(Day), bought.OrderId);
            Assert.Equal(PortfolioRuns.IdOf(PortfolioId, new OrderKey(AccountId, Aaa, OrderSide.Buy), Day), bought.TradeAllocationId);

            // Decided today: the same facts later in the window decide nothing more, a restart included.
            var decided = facts with { Runs = [Run(Day, PortfolioRunOutcome.Decided)] };
            Assert.True(PortfolioRuns.Of(Close.AddMinutes(-5), true, Schedule(), decided).IsEmpty);

            // The next market day decides again.
            Assert.Equal(PortfolioRunOutcome.Decided, PortfolioRuns.Of(Close.AddDays(1).AddMinutes(-10), true, Schedule(), decided).Runs.Single().Run.Outcome);
        }

        [Fact]
        public void SalesAreSentFirstThenPurchasesFromTheLargest()
        {
            // Founder, December 17: a broker fills purchases in the order they arrive, so if the cash runs short only the smallest
            // are refused.  All at $100: buy 5 AAA ($500), buy 30 BBB ($3,000); then sell 4 BBB, buy 10 AAA.
            var bought = PortfolioRuns.Of(Close.AddMinutes(-10), true, Schedule(), Facts(allocations: [Buy(Aaa, 5m), Buy(Bbb, 30m)]));
            Assert.Equal([Bbb, Aaa], bought.Inserted.Select(item => item.Allocation.AssetId));

            var both = PortfolioRuns.Of(Close.AddMinutes(-10), true, Schedule(), Facts(allocations: [Buy(Aaa, 10m), Sell(Bbb, 4m)]));
            Assert.Equal([OrderSide.Sell, OrderSide.Buy], both.Inserted.Select(item => item.Allocation.Side));
        }

        [Fact]
        public void APortfolioAtItsTargetsDecidesNothingToTradeAndStillDecides()
        {
            var changes = PortfolioRuns.Of(Close.AddMinutes(-10), true, Schedule(), Facts(allocations: []));
            Assert.Empty(changes.Inserted);
            Assert.Equal(PortfolioRunOutcome.Decided, changes.Runs.Single().Run.Outcome);
        }

        [Fact]
        public void APortfolioWaitsForEveryPriceAndPastTheCutoffHasMissedTheClose()
        {
            var unpriced = Facts(allocations: [Buy(Aaa, 10m)], priced: [Aaa]);   // Bbb targeted, no price from the window
            Assert.True(PortfolioRuns.Of(Close.AddMinutes(-10), true, Schedule(), unpriced).IsEmpty);

            var missed = PortfolioRuns.Of(Close.AddMinutes(1), true, Schedule(), unpriced);
            Assert.Equal((PortfolioRunOutcome.Missed, Day), (missed.Runs.Single().Run.Outcome, missed.Runs.Single().Run.TradingDay));
            Assert.Empty(missed.Inserted);

            // At its targets past the cutoff, nothing was missed; before the run, nothing happens; trading off, nothing either.
            Assert.True(PortfolioRuns.Of(Close.AddMinutes(1), true, Schedule(), Facts(allocations: [])).IsEmpty);
            Assert.True(PortfolioRuns.Of(Close.AddMinutes(-20), true, Schedule(), Facts(allocations: [Buy(Aaa, 10m)])).IsEmpty);
            Assert.True(PortfolioRuns.Of(Close.AddMinutes(-10), false, Schedule(), Facts(allocations: [Buy(Aaa, 10m)])).IsEmpty);

            // The breach is a warning on the portfolio, until the next run's outcome replaces it.
            var breach = MissedCloseBreachRule.BreachOf(new PortfolioRunFact(new PortfolioRunDto { PortfolioId = PortfolioId, Currency = "USD", TradingDay = Day, Outcome = PortfolioRunOutcome.Missed, Time = Close }));
            Assert.Equal((PortfolioId, AlertSeverity.Warning, "Didn't trade at the close on December 9."), (breach.NodeId, breach.Severity, breach.Message));
        }

        [Fact]
        public void AFilledTradeIsDeletedAndOneAtTheBrokerIsExecuting()
        {
            var stored = Stored(10m, TradeAllocationStatus.Open);
            var filled = PortfolioRuns.Of(Close.AddMinutes(30), true, Schedule(), Facts(stored: [stored], orders: [Order(stored, BrokerOrderStatus.Filled, OrderStatus.Filled, 10m)]));
            Assert.Equal(stored.TradeAllocationId, filled.Deleted.Single().Id);

            var working = PortfolioRuns.Of(Close.AddMinutes(-5), true, Schedule(), Facts(stored: [stored], orders: [Order(stored, BrokerOrderStatus.PartiallyFilled, OrderStatus.PartiallyFilled, 4m)]));
            var row = working.Updated.Single();
            Assert.Equal((TradeAllocationStatus.Executing, 4m), (row.Status, row.Filled));
        }

        [Fact]
        public void AFailedTradeStaysUntilItIsClearedAndHoldsItsAssetBack()
        {
            var stored = Stored(10m, TradeAllocationStatus.Open);
            var rejected = PortfolioRuns.Of(Close.AddMinutes(-5), true, Schedule(), Facts(stored: [stored], orders: [Order(stored, BrokerOrderStatus.Rejected, OrderStatus.New, 0m)]));
            Assert.Equal(TradeAllocationStatus.Failed, rejected.Updated.Single().Status);

            // The rest of a partial fill fails the same way.
            var expired = PortfolioRuns.Of(Close.AddMinutes(5), true, Schedule(), Facts(stored: [stored], orders: [Order(stored, BrokerOrderStatus.Expired, OrderStatus.PartiallyFilled, 6m)]));
            Assert.Equal((TradeAllocationStatus.Failed, 6m), (expired.Updated.Single().Status, expired.Updated.Single().Filled));

            // Failed, it stays (nothing changes) until the person clears it; then it is deleted, both legs with it.
            var failed = Stored(10m, TradeAllocationStatus.Failed);
            Assert.True(PortfolioRuns.Of(Close.AddMinutes(30), true, Schedule(), Facts(stored: [failed], orders: [Order(failed, BrokerOrderStatus.Rejected, OrderStatus.New, 0m)])).IsEmpty);
            var cleared = Facts(stored: [failed], orders: [Order(failed, BrokerOrderStatus.Rejected, OrderStatus.New, 0m)]) with { Cleared = [new AllocationClearedEvent { TradeAllocationId = failed.TradeAllocationId }] };
            Assert.Equal(failed.TradeAllocationId, PortfolioRuns.Of(Close.AddMinutes(30), true, Schedule(), cleared).Deleted.Single().Id);

            // Until cleared, what it stands for counts as placed, so its asset isn't traded again, and it is an error on its account.
            Assert.Equal(10m, PortfolioRuns.RemainingOf(failed));
            var target = new TargetWeight(PortfolioId, Aaa, "USD", 0.1m, 0.005m, false);
            var balance = Balancing.Of(target, Trading(), 10_000m, 100m, [], [], PortfolioRuns.RemainingOf(failed))!;
            Assert.Null(Balancing.AllocationOf(balance with { Placed = balance.Placed - 10m }) is { } fresh && fresh.Unplaced == 0m ? null : Balancing.AllocationOf(balance) is { Unplaced: > 0m } ? balance : null);
            var breach = TradeFailedBreachRule.BreachOf(failed);
            Assert.Equal((AccountId, AlertSeverity.Error), (breach.NodeId, breach.Severity));
        }

        private static TradingSchedule Schedule()
        {
            var options = new BrokerOptions();
            options.Schedules["Simulator"] = new BrokerSchedule { Run = TimeSpan.FromMinutes(45), Cutoff = TimeSpan.FromHours(4) };
            return new TradingSchedule(Options.Create(options));
        }

        private static TradingAccount Trading() => new(PortfolioId, "USD", AccountId, Cash);

        private static RunFacts Facts(IReadOnlyList<Allocation>? allocations = null, IReadOnlyList<Guid>? priced = null, IReadOnlyList<TradeAllocationFact>? stored = null, IReadOnlyList<OrderState>? orders = null) =>
            new(
                [new TargetSet(PortfolioId, "USD", [new TargetWeight(PortfolioId, Aaa, "USD", 0.1m, 0.005m, false), new TargetWeight(PortfolioId, Bbb, "USD", 0.2m, 0.005m, false)])],
                [.. (priced ?? [Aaa, Bbb]).Select(assetId => new Balance(PortfolioId, AccountId, assetId, "USD", Cash, 100m, 0m, 0m, 0m, 0m, 0m, 0m))],
                allocations ?? [],
                orders ?? [],
                stored ?? [],
                [],
                [],
                [Trading()],
                [new AccountFact(new AccountDto { AccountId = AccountId, AccountType = AccountType.Brokerage, InstitutionId = InstitutionId })],
                [new InstitutionFact(new InstitutionDto { InstitutionId = InstitutionId, Name = "Schwab", Source = EventSource.Schwab, SettlementAssetId = Cash })]);

        private static Allocation Buy(Guid assetId, decimal quantity) => new(Guid.NewGuid(), Guid.NewGuid(), PortfolioId, AccountId, assetId, "USD", Cash, OrderSide.Buy, quantity, 0m, 100m);

        private static Allocation Sell(Guid assetId, decimal quantity) => new(Guid.NewGuid(), Guid.NewGuid(), PortfolioId, AccountId, assetId, "USD", Cash, OrderSide.Sell, quantity, 0m, 100m);

        private static PortfolioRunFact Run(DateOnly day, PortfolioRunOutcome outcome) =>
            new(new PortfolioRunDto { PortfolioId = PortfolioId, Currency = "USD", TradingDay = day, Outcome = outcome, Time = Close, RowVersion = 1 });

        private static TradeAllocationFact Stored(decimal quantity, TradeAllocationStatus status) =>
            new(new TradeAllocationDto
            {
                TradeAllocationId = PortfolioRuns.IdOf(PortfolioId, new OrderKey(AccountId, Aaa, OrderSide.Buy), Day),
                PortfolioId = PortfolioId,
                AccountId = AccountId,
                AssetId = Aaa,
                SettlementAssetId = Cash,
                Currency = "USD",
                Side = OrderSide.Buy,
                TradingDay = Day,
                Quantity = quantity,
                Price = 100m,
                Status = status,
                OrderId = new OrderKey(AccountId, Aaa, OrderSide.Buy).OrderIdOn(Day),
                RowVersion = 1,
            });

        private static OrderState Order(TradeAllocationFact stored, BrokerOrderStatus broker, OrderStatus status, decimal filled) =>
            new(
                stored.OrderId,
                stored.OrderId,
                null,
                null,
                OrderOrigin.Rebalance,
                null,
                status,
                false,
                0m,
                [new LegState(1, stored.AssetId, Instruction.Buy, OrderSide.Buy, stored.Quantity, stored.Quantity, 0m, filled, 0m, 0m, [new AllocationState(stored.AccountId, stored.Quantity, filled, stored.Quantity - filled, 0m)])],
                [new BrokerOrderState(Guid.NewGuid(), stored.AccountId, broker, [], 0m)]);
    }
}
