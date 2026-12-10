// <copyright file="StateMachineTests.cs" company="Tangent Atlas">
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
    using server::AtlasLedger.Model;
    using server::AtlasLedger.Model.Primary;
    using server::AtlasLedger.Server.Holdings;
    using server::AtlasLedger.Server.Orders;
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// The state machine's arithmetic (state-machine design §3–§9): whole shares, keys made from what a record is, an index's
    /// members and weights, a pool's targets, the balancing rule, the pair invariant, and the alerts kept in line with the
    /// breaches.
    /// </summary>
    public sealed class StateMachineTests
    {
        private static readonly Guid PortfolioId = Guid.NewGuid();

        private static readonly Guid AccountId = Guid.NewGuid();

        private static readonly Guid OtherAccountId = Guid.NewGuid();

        private static readonly Guid Dollars = Guid.NewGuid();

        private static readonly Guid Aaa = Guid.NewGuid();

        private static readonly Guid Bbb = Guid.NewGuid();

        private static readonly Guid Ccc = Guid.NewGuid();

        private static readonly Guid Bills = Guid.NewGuid();

        private static readonly Guid Pmd = Guid.NewGuid();

        private static readonly TradingAccount Trading = new(PortfolioId, "USD", AccountId, Dollars);

        [Fact]
        public void WholeSharesRoundToTheNearestAndTiesToTheEvenShare()
        {
            Assert.Equal(10m, WholeShares.Round(10.4m));
            Assert.Equal(11m, WholeShares.Round(10.6m));
            Assert.Equal(10m, WholeShares.Round(10.5m));
            Assert.Equal(12m, WholeShares.Round(11.5m));
            Assert.Equal(-10m, WholeShares.Round(-10.5m));
        }

        [Fact]
        public void AKeyIsMadeFromWhatARecordIsAndIsTheSameEveryTime()
        {
            // A company by its CIK, whatever its leading zeros, in a currency: the same key before and after a restart.
            var apple = SecurityKeys.ForCompany("0000320193", "USD");
            Assert.Equal(apple, SecurityKeys.ForCompany("320193", "usd"));
            Assert.NotEqual(apple, SecurityKeys.ForCompany("320193", "PMD"));
            Assert.Equal(5, apple.Version);

            // Allocations and orders likewise: the same imbalance is the same allocation, and one order a day per side.
            Assert.Equal(Allocation.KeysOf(PortfolioId, AccountId, Aaa, OrderSide.Buy), Allocation.KeysOf(PortfolioId, AccountId, Aaa, OrderSide.Buy));
            Assert.NotEqual(Allocation.KeysOf(PortfolioId, AccountId, Aaa, OrderSide.Buy).Asset, Allocation.KeysOf(PortfolioId, AccountId, Aaa, OrderSide.Sell).Asset);
            var key = new OrderKey(AccountId, Aaa, OrderSide.Buy);
            Assert.Equal(key.OrderIdOn(new DateOnly(2026, 12, 9)), new OrderKey(AccountId, Aaa, OrderSide.Buy).OrderIdOn(new DateOnly(2026, 12, 9)));
            Assert.NotEqual(key.OrderIdOn(new DateOnly(2026, 12, 9)), key.OrderIdOn(new DateOnly(2026, 12, 10)));
        }

        [Fact]
        public void ARestrictedCompanyIsPassedOverAndTheNextInRankTakesItsPlace()
        {
            var ranked = new[] { "AAPL", "MSFT", "NVDA", "AMZN" };
            var (members, passed) = IndexWeights.Choose(ranked, 3, code => code == "MSFT");
            Assert.Equal(["AAPL", "NVDA", "AMZN"], members);
            Assert.Equal(["MSFT"], passed);

            // Fewer companies than asked for: all of them.
            Assert.Equal(["AAPL", "MSFT"], IndexWeights.Choose(ranked.Take(2), 3, _ => false).Members);
        }

        [Fact]
        public void AMembersWeightIsItsValueAtTheRebalanceOverTheMembersTotal()
        {
            // The ranking day's value grown by the total return after the ranking's close through the rebalance's: 10% for the
            // first company, nothing for the second.
            var returns = new Dictionary<DateOnly, double> { [new DateOnly(2026, 12, 11)] = 0.5, [new DateOnly(2026, 12, 14)] = 0.05, [new DateOnly(2026, 12, 18)] = 0.047619047619047616, [new DateOnly(2026, 12, 21)] = 0.5 };
            var growth = IndexWeights.Growth(returns, new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18));
            Assert.Equal(1.1m, Math.Round(growth, 10));
            var weights = IndexWeights.Weigh([("A", 100m * growth), ("B", 90m)], member => member.Item2);
            Assert.Equal([0.55m, 0.45m], weights.Select(pair => Math.Round(pair.Weight, 10)));
            Assert.Equal(1m, Math.Round(weights.Sum(pair => pair.Weight), 12));
            Assert.Empty(IndexWeights.Weigh(new (string, decimal)[] { ("A", 0m) }, member => member.Item2));
        }

        [Fact]
        public void IndexMembersAreHeldInTheBrokersCurrencyAsAssetsKeyedOnTheirCik()
        {
            var index = new IndexModelFact(new IndexModelDto { ModelId = Guid.NewGuid(), Companies = 2, IndexCode = "TA500", VolatilityTarget = 0.15m });
            var ranked = new[]
            {
                new RankedCompanyFact("TA500", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18), 1, "320193", "AAPL", "Apple Inc.", 600m),
                new RankedCompanyFact("TA500", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18), 2, "789019", "MSFT", "Microsoft", 300m),
                new RankedCompanyFact("TA500", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18), 3, "1045810", "NVDA", "Nvidia", 100m),
            };
            var set = IndexMemberRule.MembersOf(PortfolioId, index, "PMD", ranked, new HashSet<string> { RestrictedSetRule.KeyOf("Ticker", " msft ") });
            Assert.Equal(["AAPL", "NVDA"], set.Members.Select(member => member.Code));
            Assert.Equal([0.857143m, 0.142857m], set.Members.Select(member => Math.Round(member.Weight, 6)));
            Assert.Equal(SecurityKeys.ForCompany("320193", "PMD"), set.Members[0].AssetId);
            Assert.All(set.Members, member => Assert.Equal("PMD", member.Currency));
        }

        [Fact]
        public void TargetsNameTheLinesZeroWhatIsHeldUnnamedAndLeaveTheRestToTheReserve()
        {
            var lines = new[] { Line(Aaa, 0.3m), Line(Bbb, 0.2m), Line(Pmd, 0.5m, "PMD") };
            var set = Targets.For(Trading, 0.005m, lines, 0.5m, held: [Aaa, Ccc, Dollars], Assets(), _ => false, Bills)!;
            var byAsset = set.Targets.ToDictionary(target => target.AssetId);

            // The lines at the thermostat's share; CCC held and unnamed: zero; BIL the remainder; the dollars no target.
            Assert.Equal((0.15m, 0.10m, 0m), (byAsset[Aaa].Fraction, byAsset[Bbb].Fraction, byAsset[Ccc].Fraction));
            Assert.Equal((0.75m, true), (byAsset[Bills].Fraction, byAsset[Bills].IsReserve));
            Assert.False(byAsset.ContainsKey(Dollars));
            Assert.False(byAsset.ContainsKey(Pmd));   // another currency's line is another pool's

            // A restricted line is held at zero, and its weight goes to the reserve.
            var restricted = Targets.For(Trading, 0.005m, lines, 1m, held: [], Assets(), assetId => assetId == Bbb, Bills)!.Targets.ToDictionary(target => target.AssetId);
            Assert.Equal((0m, 0.7m), (restricted[Bbb].Fraction, restricted[Bills].Fraction));

            // A line with no weight is left as it is: no target, not even zero.  A currency with no lines is left alone.
            Assert.DoesNotContain(Targets.For(Trading, 0.005m, [Line(Aaa, 0.3m), Line(Bbb, null)], 1m, held: [Bbb], Assets(), _ => false, null)!.Targets, target => target.AssetId == Bbb);
            Assert.Null(Targets.For(Trading, 0.005m, [Line(Pmd, 1m, "PMD")], 1m, held: [Aaa], Assets(), _ => false, null));
        }

        [Fact]
        public void TheGapIsTheTargetInWholeSharesLessWhatThePoolHolds()
        {
            // $1,000,000 pool, AAA at $100 with a 30% target: 3,000 shares; 1,000 held in the trading account, 500 in another.
            var target = new TargetWeight(PortfolioId, Aaa, "USD", 0.3m, 0.005m, false);
            var balance = Balancing.Of(target, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 1_000m), Position(OtherAccountId, Aaa, 500m)], [])!;
            Assert.Equal((3_000m, 1_500m, 1_500m, 0m), (balance.TargetShares, balance.Held, balance.Quantity, balance.Unreachable));
            var allocation = Balancing.AllocationOf(balance)!;
            Assert.Equal((OrderSide.Buy, 1_500m, 0m, 150_000m, -150_000m), (allocation.Side, allocation.Quantity, allocation.Placed, allocation.Value, allocation.SettlementValue));

            // 29.95 shares' worth rounds to the nearest: 2,995.5 → 2,996.
            Assert.Equal(2_996m, Balancing.Of(target with { Fraction = 0.29955m }, Trading, 1_000_000m, 100m, [], [])!.TargetShares);
        }

        [Fact]
        public void ASaleNeverExceedsWhatTheTradingAccountHolds()
        {
            // Zero target; 100 held in the trading account and 400 in an account the model doesn't trade.
            var target = new TargetWeight(PortfolioId, Aaa, "USD", 0m, 0.005m, false);
            var balance = Balancing.Of(target, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 100m), Position(OtherAccountId, Aaa, 400m)], [])!;
            Assert.Equal((-100m, 400m), (balance.Quantity, balance.Unreachable));
            Assert.Equal((OrderSide.Sell, 100m), (Balancing.AllocationOf(balance)!.Side, Balancing.AllocationOf(balance)!.Quantity));
        }

        [Fact]
        public void AGapInsideTheBandIsNoAllocationUnlessAnOrderIsAlreadyPlaced()
        {
            // The band is half a percent of $1,000,000: $5,000.  A gap of 40 shares at $100 ($4,000) is left alone.
            var target = new TargetWeight(PortfolioId, Aaa, "USD", 0.3m, 0.005m, false);
            Assert.Null(Balancing.AllocationOf(Balancing.Of(target, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 2_960m)], [])!));

            // With 1,000 shares of a buy still open, the allocation carries what is placed, and nothing more is ordered.
            var placed = Balancing.Of(target, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 1_960m)], [WorkingBuy(Aaa, AccountId, 1_000m)])!;
            var allocation = Balancing.AllocationOf(placed)!;
            Assert.Equal((1_040m, 1_000m, 1_000m, 0m), (placed.Quantity, placed.Placed, allocation.Quantity, allocation.Unplaced));
        }

        [Fact]
        public void EveryPairsLegsSumToZero()
        {
            // The invariant (state-machine design §6), across prices, pools and holdings.
            var random = new Random(20261209);
            for (var trial = 0; trial < 1_000; trial++)
            {
                var target = new TargetWeight(PortfolioId, Aaa, "USD", (decimal)random.NextDouble(), 0.005m, false);
                var unit = Math.Round((decimal)(random.NextDouble() * 500) + 0.01m, 4);
                var pool = Math.Round((decimal)(random.NextDouble() * 5_000_000), 2);
                var balance = Balancing.Of(target, Trading, pool, unit, [Position(AccountId, Aaa, random.Next(0, 20_000))], []);
                if (balance is not null && Balancing.AllocationOf(balance) is { } allocation)
                {
                    Assert.Equal(0m, allocation.Value + allocation.SettlementValue);
                    Assert.Equal(Dollars, allocation.SettlementAssetId);
                }
            }
        }

        [Fact]
        public void TheAlertsFollowTheBreachesOneRecordPerBreach()
        {
            var nodeId = Guid.NewGuid();
            var waiting = new Breach("CurrencyWaits USD", nodeId, AlertSeverity.Warning, "Its USD holdings wait for prices.", "1 holding.");
            var noPrimary = new Breach(BreachRules.NoPrimaryBroker, nodeId, AlertSeverity.Warning, "Choose the account.", null);

            // A new breach opens an alert, keyed on its rule and subject.
            Assert.NotNull(BreachReconciler.Reconcile([waiting], []));

            // An unchanged breach changes nothing; a gone one closes its alert; a changed one replaces it.
            var stored = Alert(waiting);
            Assert.Null(BreachReconciler.Reconcile([waiting], [stored]));
            Assert.NotNull(BreachReconciler.Reconcile([], [stored]));
            Assert.NotNull(BreachReconciler.Reconcile([waiting with { Detail = "2 holdings." }], [stored]));
            Assert.NotNull(BreachReconciler.Reconcile([waiting, noPrimary], [stored]));
            Assert.Null(BreachReconciler.Reconcile([waiting, waiting], [stored]));
        }

        private static ModelLine Line(Guid assetId, decimal? fraction, string currency = "USD") => new(PortfolioId, Guid.Empty, assetId, currency, fraction, false, false);

        private static PositionState Position(Guid accountId, Guid assetId, decimal quantity) =>
            new(accountId, assetId, AssetType.Equity, "USD", 1m, 1m, quantity, null, false, DateTimeOffset.UnixEpoch, 1);

        private static OrderState WorkingBuy(Guid assetId, Guid accountId, decimal remaining) =>
            new(
                Guid.NewGuid(),
                Guid.NewGuid(),
                null,
                null,
                OrderOrigin.Rebalance,
                null,
                OrderStatus.Working,
                false,
                0m,
                [new LegState(1, assetId, Instruction.Buy, OrderSide.Buy, remaining, remaining, 0m, 0m, 0m, 0m, [new AllocationState(accountId, remaining, 0m, remaining, 0m)])],
                [new BrokerOrderState(Guid.NewGuid(), accountId, BrokerOrderStatus.Working, [], 0m)]);

        private static AlertFact Alert(Breach breach) =>
            new(new AlertDto { AlertId = SecurityKeys.Named("Alert", breach.Rule, breach.NodeId), NodeId = breach.NodeId, Rule = breach.Rule, Severity = breach.Severity, Message = breach.Message, Detail = breach.Detail });

        private static Dictionary<Guid, AssetFact> Assets() => new[]
        {
            Asset(Aaa, AssetType.Equity, "USD"),
            Asset(Bbb, AssetType.Equity, "USD"),
            Asset(Ccc, AssetType.Equity, "USD"),
            Asset(Bills, AssetType.Fund, "USD"),
            Asset(Dollars, AssetType.Cash, "USD"),
            Asset(Pmd, AssetType.Equity, "PMD"),
        }.ToDictionary(asset => asset.AssetId);

        private static AssetFact Asset(Guid assetId, AssetType type, string currency) =>
            new(new AssetDto { AssetId = assetId, AssetType = type, QuoteCurrency = currency, QuantityFactor = 1m, PriceFactor = 1m });
    }
}
