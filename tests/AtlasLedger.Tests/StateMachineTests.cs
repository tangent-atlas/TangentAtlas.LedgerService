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
        public void TheRankingInForceIsTheLatestWhoseRebalanceHasClosed()
        {
            // Founder, December 11: the website and the ledger agree at all times, by the shared library's rules.  December 11's
            // ranking takes effect at the close of December 18 (4:00 pm in New York); until then September's stays in force.
            var september = new DateOnly(2026, 9, 11);
            var december = new DateOnly(2026, 12, 11);
            DateOnly[] rankings = [december, september];
            var decemberClose = new DateTimeOffset(2026, 12, 18, 21, 0, 0, TimeSpan.Zero);   // 4:00 pm EST

            Assert.Equal(september, IndexRankings.InForce(rankings, day => day, new DateTimeOffset(2026, 12, 11, 17, 0, 0, TimeSpan.Zero)));
            Assert.Equal(september, IndexRankings.InForce(rankings, day => day, decemberClose.AddMinutes(-1)));
            Assert.Equal(december, IndexRankings.InForce(rankings, day => day, decemberClose));
            Assert.Equal(default, IndexRankings.InForce(rankings, day => day, new DateTimeOffset(2026, 9, 18, 19, 59, 0, TimeSpan.Zero)));

            // Weighted by its value at that rebalance: the ranking's trading-day value grown through December 18.
            var returns = new Dictionary<DateOnly, double> { [new DateOnly(2026, 12, 9)] = 0.1, [new DateOnly(2026, 12, 18)] = 0.1, [new DateOnly(2026, 12, 21)] = 0.5 };
            Assert.Equal(121m, Math.Round(IndexRankings.RebalanceValue(100m, returns, new DateOnly(2026, 12, 8), december), 10));
        }

        [Fact]
        public void TheRebalanceIsTradedByTheNewRankingFromTheStartOfItsDay()
        {
            // December 17: the rebalance's orders are sent before the close of December 18 and filled at it, so from midnight
            // in New York that day they are sized by December's ranking, as the forward test trades it.
            var september = new DateOnly(2026, 9, 11);
            var december = new DateOnly(2026, 12, 11);
            DateOnly[] rankings = [december, september];
            var midnight = new DateTimeOffset(2026, 12, 18, 5, 0, 0, TimeSpan.Zero);   // 12:00 am EST

            Assert.Equal(september, IndexRankings.TradedBy(rankings, day => day, midnight.AddMinutes(-1)));
            Assert.Equal(december, IndexRankings.TradedBy(rankings, day => day, midnight));
            Assert.Equal(december, IndexRankings.TradedBy(rankings, day => day, new DateTimeOffset(2026, 12, 18, 20, 55, 0, TimeSpan.Zero)));   // 3:55 pm
            Assert.Equal(december, IndexRankings.TradedBy(rankings, day => day, new DateTimeOffset(2026, 12, 21, 21, 0, 0, TimeSpan.Zero)));
            Assert.Equal(september, IndexRankings.InForce(rankings, day => day, new DateTimeOffset(2026, 12, 18, 20, 55, 0, TimeSpan.Zero)));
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
            var set = IndexMemberRule.MembersOf(PortfolioId, index, "PMD", ranked, new HashSet<string> { RestrictedSetRule.KeyOf("Ticker", " msft ") }, []);
            Assert.Equal(["AAPL", "NVDA"], set.Members.Select(member => member.Code));
            Assert.Equal([0.857143m, 0.142857m], set.Members.Select(member => Math.Round(member.Weight, 6)));
            Assert.Equal(SecurityKeys.ForCompany("320193", "PMD"), set.Members[0].AssetId);
            Assert.All(set.Members, member => Assert.Equal("PMD", member.Currency));

            // The restricted company isn't held, but it has an asset made for it, so it is priced and can be followed.
            Assert.Equal(("MSFT", 0m, SecurityKeys.ForCompany("789019", "PMD")), (set.PassedOver.Single().Code, set.PassedOver[0].Weight, set.PassedOver[0].AssetId));
            Assert.Equal(["AAPL", "MSFT", "NVDA"], CompanyAssetsRule.MissingOf([set], [], []).Select(member => member.Code).Order());
        }

        [Fact]
        public void AnIndexHoldsACompanyAsTheListingAPersonAddedAndLeavesOutOneWhoseTickerIsAnotherCompanys()
        {
            // December 26: KO typed in by hand kept its ticker, so the company's asset was never made and the index waited for it.
            var index = new IndexModelFact(new IndexModelDto { ModelId = Guid.NewGuid(), Companies = 2, IndexCode = "TA500", VolatilityTarget = 0.15m });
            var ranked = new[]
            {
                new RankedCompanyFact("TA500", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18), 1, "21344", "KO", "Coca-Cola", 600m),
                new RankedCompanyFact("TA500", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18), 2, "2000", "BBB", "New BBB", 300m),
                new RankedCompanyFact("TA500", new DateOnly(2026, 12, 11), new DateOnly(2026, 12, 18), 3, "1045810", "NVDA", "Nvidia", 200m),
            };
            var typed = Guid.CreateVersion7();
            var old = SecurityKeys.ForCompany("1000", "PMD");
            var symbols = new[] { Ticker("KO", "PMD", typed), Ticker("BBB", "PMD", old), Ticker("NVDA", "USD", Guid.NewGuid()) };

            var set = IndexMemberRule.MembersOf(PortfolioId, index, "PMD", ranked, new HashSet<string>(), symbols);

            Assert.Equal([("KO", typed, 0.75m), ("NVDA", SecurityKeys.ForCompany("1045810", "PMD"), 0.25m)], set.Members.Select(member => (member.Code, member.AssetId, member.Weight)));
            Assert.Equal("New BBB", Assert.Single(set.Taken).Name);
            Assert.Empty(set.PassedOver);

            // Once a company has its own asset, that is the one it is held as, even under a new ticker.
            var renamed = IndexMemberRule.MembersOf(PortfolioId, index, "PMD", ranked[..1], new HashSet<string>(), [Ticker("KO", "PMD", typed), Ticker("KOLD", "PMD", SecurityKeys.ForCompany("21344", "PMD"))]);
            Assert.Equal(SecurityKeys.ForCompany("21344", "PMD"), renamed.Members.Single().AssetId);

            static SymbolFact Ticker(string code, string currency, Guid assetId) => new(new SymbolDto { Scheme = SymbolScheme.Ticker, Code = code, Currency = currency, NodeId = assetId });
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
        public void APersonalIndexWritesEachCompanyAsAShareOfTheWholePortfolioARestrictionAsZeroAndTheReserveTheRest()
        {
            // Founder, December 11: the model holds the weights.  AAA and BBB 60/40 among the stocks, half the portfolio in
            // stocks: 30% and 20% of the whole; CCC restricted, an explicit zero; BIL, the reserve, the other half.
            var model = Guid.NewGuid();
            var rows = IndexModelWeights.Wanted(model, Members((Aaa, 0.6m), (Bbb, 0.4m)), Share(0.5m, 0.5m, tradeAll: true), [], [Ccc], Bills)!.ToDictionary(row => row.AssetId, row => row.Fraction);
            Assert.Equal((0.3m, 0.2m, 0m, 0.5m), (rows[Aaa], rows[Bbb], rows[Ccc], rows[Bills]));
            Assert.Equal(1m, rows.Values.Sum());
            Assert.All(IndexModelWeights.Wanted(model, Members((Aaa, 0.6m), (Bbb, 0.4m)), Share(0.5m, 0.5m, tradeAll: true), [], [], null)!, row => Assert.Equal(model, row.ModelId));

            // No share (too few closes, or no blend reaches the target): the model holds no rows, so nothing trades.
            var stored = Stored(model, (Aaa, 0.3m), (Bbb, 0.2m), (Ccc, 0m), (Bills, 0.5m));
            Assert.Empty(IndexModelWeights.Wanted(model, Members((Aaa, 0.6m), (Bbb, 0.4m)), Share(null, null), stored, [Ccc], Bills)!);
            Assert.Null(IndexModelWeights.Wanted(model, Members((Aaa, 0.6m), (Bbb, 0.4m)), Share(null, null), [], [Ccc], Bills));
        }

        [Fact]
        public void AnIndexsRowsStayAsWrittenInsideTheThermostatsBandAndAreRewrittenPastItOrForANewRanking()
        {
            var model = Guid.NewGuid();
            var members = Members((Aaa, 0.6m), (Bbb, 0.4m));
            var stored = Stored(model, (Aaa, 0.3m), (Bbb, 0.2m), (Bills, 0.5m));

            // Inside the band the share held drifts (51%); the rows stay at 50%.  A rebalance day's trade-all at the share held
            // is not the thermostat moving, so it changes nothing either.
            Assert.Null(IndexModelWeights.Wanted(model, members, Share(0.51m, 0.505m), stored, [], Bills));
            Assert.Null(IndexModelWeights.Wanted(model, members, Share(0.51m, 0.505m, tradeAll: true), stored, [], Bills));

            // Past the band the measure is the share: every row is rewritten at 56%.
            var past = IndexModelWeights.Wanted(model, members, Share(0.56m, 0.56m, tradeAll: true), stored, [], Bills)!.ToDictionary(row => row.AssetId, row => row.Fraction);
            Assert.Equal((0.336m, 0.224m, 0.44m), (past[Aaa], past[Bbb], past[Bills]));

            // A new ranking (BBB now 50/50 with CCC; AAA gone), inside the band: written at the share held, AAA's row deleted.
            var ranked = IndexModelWeights.Wanted(model, Members((Bbb, 0.5m), (Ccc, 0.5m)), Share(0.51m, 0.505m), stored, [], Bills)!.ToDictionary(row => row.AssetId, row => row.Fraction);
            Assert.Equal((0.255m, 0.255m, 0.49m, false), (ranked[Bbb], ranked[Ccc], ranked[Bills], ranked.ContainsKey(Aaa)));

            // A restriction added: its zero row is new, so the rows are written again.
            Assert.Contains(IndexModelWeights.Wanted(model, members, Share(0.51m, 0.505m), stored, [Ccc], Bills)!, row => row.AssetId == Ccc && row.Fraction == 0m);
        }

        [Fact]
        public void TheThermostatMovesTheRowsOnlyAtTheRunOnTheDaysOwnPrices()
        {
            var today = new DateOnly(2026, 12, 23);
            var yesterday = today.AddDays(-1);
            var due = new RunDue(PortfolioId, "USD", today);
            var asOfYesterday = Share(0.56m, 0.56m, tradeAll: true) with { Through = yesterday };
            var asOfToday = asOfYesterday with { Through = today };

            // At the run: on today's prices, not while one is missing and the measure is still yesterday's.
            Assert.True(IndexModelWeights.CanMove(asOfToday, due, yesterday, isNewlySaved: false));
            Assert.False(IndexModelWeights.CanMove(asOfYesterday, due, yesterday, isNewlySaved: true));

            // In the evening, on the day's closes: the day is decided.
            Assert.False(IndexModelWeights.CanMove(asOfToday, null, today, isNewlySaved: false));

            // New settings show at once, but not on yesterday's measure once today has been traded.
            Assert.True(IndexModelWeights.CanMove(asOfYesterday, null, yesterday, isNewlySaved: true));
            Assert.True(IndexModelWeights.CanMove(asOfToday, null, today, isNewlySaved: true));
            Assert.False(IndexModelWeights.CanMove(asOfYesterday, null, today, isNewlySaved: true));

            // A target of zero measures nothing, and needs no prices.
            Assert.True(IndexModelWeights.CanMove(asOfToday with { Through = null }, null, today, isNewlySaved: false));

            // Not allowed to move, the rows stay as written past the band; a new member is still written.
            var model = Guid.NewGuid();
            var stored = Stored(model, (Aaa, 0.3m), (Bbb, 0.2m), (Bills, 0.5m));
            Assert.Null(IndexModelWeights.Wanted(model, Members((Aaa, 0.6m), (Bbb, 0.4m)), asOfToday, stored, [], Bills, canMove: false));
            Assert.NotNull(IndexModelWeights.Wanted(model, Members((Aaa, 0.6m), (Ccc, 0.4m)), asOfToday, stored, [], Bills, canMove: false));
        }

        [Fact]
        public void TheThermostatMovesTheRowsOnceForARun()
        {
            var modelId = Guid.NewGuid();
            var model = new ModelFact(new ModelDto { ModelId = modelId, Name = "Joe 2 at 15%", ModelKind = ModelKind.ConstantWeightIndex, CashRule = CashRule.None, Band = 0.005m, RowVersion = 1 });
            var today = new DateOnly(2026, 12, 23);
            var before = Stored(modelId, (Aaa, 0.3m));
            var move = new IndexModelWeightsDecision(PortfolioId, model, [new Weight { ModelId = modelId, AssetId = Aaa, Fraction = 0.4m }], before, today, IsRunMove: true);
            var moves = new RunMoves();
            Assert.Single(moves.Take([move]));

            // The write failed, so the rows are as they were: taken again.
            Assert.Single(moves.Take([move]));

            // Written; a quote later the measure is a hair away: the rows stand, and the run trades them.
            var hair = move with { Wanted = [new Weight { ModelId = modelId, AssetId = Aaa, Fraction = 0.4001m }], Stored = Stored(modelId, (Aaa, 0.4m)) };
            Assert.Empty(moves.Take([hair]));

            // Anything else (a restriction) is still written, and so is the next day's move.
            Assert.Single(moves.Take([hair with { IsRunMove = false }]));
            Assert.Single(moves.Take([hair with { RebalanceDay = today.AddDays(1) }]));
        }

        [Fact]
        public void TheGapIsTheTargetLessWhatThePoolHoldsBoughtAsIfThePriceRoseHalfAPercent()
        {
            // $1,000,000 pool, AAA at $100 with a 30% target: 3,000 shares; 1,000 held in the trading account, 500 in another.
            // The 1,500 to buy are $150,000 at $100.50 (the price and the 0.5% band): 1,492.5, rounded down.
            var target = new TargetWeight(PortfolioId, Aaa, "USD", 0.3m, 0.005m, false);
            var balance = Balancing.Of(target, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 1_000m), Position(OtherAccountId, Aaa, 500m)], [])!;
            Assert.Equal((2_992m, 1_500m, 1_492m, 0m), (balance.TargetShares, balance.Held, balance.Quantity, balance.Unreachable));
            var allocation = Balancing.AllocationOf(balance)!;
            Assert.Equal((OrderSide.Buy, 1_492m, 0m, 149_200m, -149_200m), (allocation.Side, allocation.Quantity, allocation.Placed, allocation.Value, allocation.SettlementValue));

            // Sold down to 500 shares: the 2,500 sold raise $250,000 even at $99.50 (2,512.6, to the nearest share).
            Assert.Equal(-2_513m, Balancing.Of(target with { Fraction = 0.05m }, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 3_000m)], [])!.Quantity);

            // A 2% band is a 2% cushion: 1,500 at $102, 1,470.6, rounded down.
            // On a rebalance day the band is zero, so no trade is too small, and the cushion stays (pre-registration §12).
            var rebalance = Balancing.Of(target with { Band = 0m, Cushion = 0.005m }, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 1_500m)], [])!;
            Assert.Equal((1_492m, 0m), (rebalance.Quantity, rebalance.Minimum));

            Assert.Equal(1_470m, Balancing.Of(target with { Band = 0.02m }, Trading, 1_000_000m, 100m, [Position(AccountId, Aaa, 1_500m)], [])!.Quantity);
        }

        [Fact]
        public void AFullyInvestedPurchaseIsPaidForAtTheCloseAfterARiseAndItsDividendsAreInvested()
        {
            // Founder, December 17: SPY Fully Invested's first purchase, 1,439 shares rounded to the nearest at $695.13, cost
            // $292 more than its $1,000,000, and a broker refuses it at the close.  Sized for a rise of its band, 0.5%, and
            // rounded down, it is paid for even then.
            var target = new TargetWeight(PortfolioId, Aaa, "USD", 1m, 0.005m, false);
            var first = Balancing.Of(target, Trading, 1_000_000m, 695.13m, [], [])!;
            Assert.Equal(1_431m, first.Quantity);
            Assert.True(first.Quantity * 695.13m * 1.005m <= 1_000_000m);
            var cash = 1_000_000m - (first.Quantity * 695.13m);

            // The next day, at the same price, what is left ($5,269, 0.53%) buys 7 shares ($4,866): inside the band, left alone.
            var same = Balancing.Of(target, Trading, 1_000_000m, 695.13m, [Position(AccountId, Aaa, first.Quantity)], [])!;
            Assert.Null(Balancing.AllocationOf(same));

            // A quarter's dividend, $3,000, brings the cash to $8,269: 11 shares ($7,646) pass the band and are bought, cushioned
            // too, so they are paid for at the close.
            cash += 3_000m;
            var topUp = Balancing.AllocationOf(Balancing.Of(target, Trading, 1_003_000m, 695.13m, [Position(AccountId, Aaa, first.Quantity)], [])!)!;
            Assert.Equal((OrderSide.Buy, 11m), (topUp.Side, topUp.Quantity));
            Assert.True(topUp.Quantity * 695.13m * 1.005m <= cash);
        }

        [Fact]
        public void TheTradingAccountNeverSpendsCashAnotherAccountHolds()
        {
            // Stress Weights A, December 28: $1,000,000 in the trading account and $200,000 beside it, 92.66% of $1,200,000 to
            // invest.  All three targets give way by the same share, to what the $1,000,000 pays for.
            var bbb = Guid.NewGuid();
            var ccc = Guid.NewGuid();
            TargetWeight Target(Guid assetId, decimal fraction, bool isReserve = false) => new(PortfolioId, assetId, "USD", fraction, 0.005m, isReserve);
            PositionValue Value(Guid accountId, Guid assetId, decimal value) => new(accountId, assetId, "USD", value, value);
            var cash = new HashSet<Guid> { Dollars };
            var set = new TargetSet(PortfolioId, "USD", [Target(Aaa, 0.6m), Target(bbb, 0.2266m), Target(ccc, 0.1m)]);
            var reach = Reach.Of(set, Trading, 1_200_000m, [Value(AccountId, Dollars, 1_000_000m), Value(OtherAccountId, Dollars, 200_000m)], cash);
            Assert.Equal(1_000_000m / 1_200_000m / 0.9266m, reach.Share, 10);
            var bought = set.Targets.Select(target => Balancing.Of(target, Trading, 1_200_000m, 100m, [], [], reach: reach)!.Quantity * 100m).ToArray();
            Assert.InRange(bought.Sum(), 990_000m, 1_000_000m);
            Assert.InRange(bought[0] / bought[2], 5.98m, 6.02m);

            // The model's own cash covers what is out of reach: the targets stand.
            Assert.Equal(1m, Reach.Of(set, Trading, 1_050_000m, [Value(AccountId, Dollars, 1_000_000m), Value(OtherAccountId, Dollars, 50_000m)], cash).Share);

            // Half the pool is AAA in the other account, already at its target: only BBB gives way, and AAA is left where it is.
            set = new TargetSet(PortfolioId, "USD", [Target(Aaa, 0.5m), Target(bbb, 0.5m)]);
            reach = Reach.Of(set, Trading, 1_000_000m, [Value(AccountId, Dollars, 300_000m), Value(OtherAccountId, Dollars, 200_000m), Value(OtherAccountId, Aaa, 500_000m)], cash);
            Assert.Equal((0.5m, 0.3m), (reach.Limit(set.Targets[0], 0.5m).Fraction, reach.Limit(set.Targets[1], 0m).Fraction));

            // The reserve asset stands in for cash, so it gives way before the stocks do.
            set = new TargetSet(PortfolioId, "USD", [Target(Aaa, 0.7m), Target(bbb, 0.3m, isReserve: true)]);
            reach = Reach.Of(set, Trading, 1_000_000m, [Value(AccountId, Dollars, 800_000m), Value(OtherAccountId, Dollars, 200_000m)], cash);
            Assert.Equal((0.7m, 0.1m), (reach.Limit(set.Targets[0], 0m).Fraction, reach.Limit(set.Targets[1], 0m).Fraction));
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
            Assert.Equal((1_034m, 1_000m, 1_000m, 0m), (placed.Quantity, placed.Placed, allocation.Quantity, allocation.Unplaced));   // 1,040 at $100.50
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

        private static IndexMember[] Members(params (Guid AssetId, decimal Weight)[] members) =>
            [.. members.Select((member, rank) => new IndexMember(PortfolioId, Guid.Empty, rank.ToString(System.Globalization.CultureInfo.InvariantCulture), "T" + rank, "Company", rank + 1, member.Weight, "USD", member.AssetId))];

        private static InvestedShare Share(decimal? share, decimal? measured, bool tradeAll = false) =>
            new(PortfolioId, "USD", share, 0.2m, null, null, 0m, null, false, measured, share, tradeAll);

        private static WeightFact[] Stored(Guid modelId, params (Guid AssetId, decimal Fraction)[] rows) =>
            [.. rows.Select(row => new WeightFact(new WeightDto { ModelId = modelId, AssetId = row.AssetId, Fraction = row.Fraction, RowVersion = 1 }))];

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
