// <copyright file="RebalancingTests.cs" company="Tangent Atlas">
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
    using Xunit;
    using EffectivePrice = server::AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// The model rules (<c>model-rules.md</c>): a weight is a fraction of its security's currency across the portfolio,
    /// read-only accounts count as held, the order is the target less what is held, the tradable accounts carry it out, and
    /// what can't be reached is flagged.  Each test is one rule or one worked example.
    /// </summary>
    public sealed class RebalancingTests
    {
        // 3:50 pm in New York on Monday, November 9, 2026 (standard time).
        private static readonly DateTimeOffset Monday = new DateTimeOffset(2026, 11, 9, 20, 50, 0, TimeSpan.Zero);

        // The accounts, in order of ID (the tie-break): Schwab, then a second tradable account, then a read-only IRA.
        private static readonly Guid Schwab = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private static readonly Guid Second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        private static readonly Guid Ira = Guid.Parse("00000000-0000-0000-0000-000000000003");

        private static readonly AssetFact Dollar = Asset(AssetType.Cash, "USD");
        private static readonly AssetFact PlayMoney = Asset(AssetType.Cash, "PMD");
        private static readonly AssetFact Spy = Asset(AssetType.Fund, "USD");
        private static readonly AssetFact Agg = Asset(AssetType.Fund, "USD");
        private static readonly AssetFact Msft = Asset(AssetType.Equity, "USD");
        private static readonly AssetFact PlaySpy = Asset(AssetType.Fund, "PMD");

        private static readonly Dictionary<Guid, decimal> Prices = new()
        {
            [Spy.AssetId] = 500m,
            [Agg.AssetId] = 100m,
            [Msft.AssetId] = 400m,
            [PlaySpy.AssetId] = 500m,
        };

        [Fact]
        public void TheTradingDayIsInNewYork()
        {
            Assert.Equal(new DateOnly(2026, 11, 9), Rebalancing.TradingDay(Monday.AddHours(3)));   // 11:50 pm in New York, still Monday
        }

        [Fact]
        public void AModelIsItsWeights()
        {
            var (joe10, other) = (Guid.NewGuid(), Guid.NewGuid());
            var weights = new[] { Weight(joe10, Spy, 0.3m), Weight(joe10, Agg, 0.2m), Weight(other, Spy, 0.9m) };
            Assert.Equal([(Spy.AssetId, 0.3m), (Agg.AssetId, 0.2m)], Rebalancing.WeightsOf(weights, joe10).OrderBy(item => item.Value).Reverse().Select(item => (item.Key, item.Value)));
            Assert.Empty(Rebalancing.WeightsOf(weights, Guid.NewGuid()));
        }

        [Fact]
        public void ALineWithNoWeightIsInTheModelButLeftAsItIs()
        {
            // model-lines-design.md: the model is SPY 50% and MSFT with no weight.  Schwab holds 100 MSFT and $460k: MSFT is
            // neither bought nor sold, and SPY's target is half of the $500k pool (500 shares).
            var (joe10, _) = (Guid.NewGuid(), 0);
            var lines = new[] { Weight(joe10, Spy, 0.5m), Weight(joe10, Msft, null) };
            Assert.Equal([Spy.AssetId], Rebalancing.WeightsOf(lines, joe10).Keys);
            Assert.Equal([Msft.AssetId], Rebalancing.UnweightedOf(lines, joe10));

            var plan = Plan(Rebalancing.WeightsOf(lines, joe10), [Position(Schwab, Msft, 100m), Position(Schwab, Dollar, 460_000m)], unweighted: Rebalancing.UnweightedOf(lines, joe10));
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 500m)], Trades(plan, Schwab));
            Assert.Empty(plan.Flags);
        }

        [Fact]
        public void AModelOfOnlyLinesWithNoWeightTradesNothing()
        {
            // Just added, not yet weighted: the currency is the model's, but nothing it holds is sold.
            var plan = Plan(Weights(), [Position(Schwab, Msft, 100m), Position(Schwab, Agg, 100m), Position(Schwab, Dollar, 10_000m)], unweighted: new HashSet<Guid> { Msft.AssetId });
            Assert.Equal([(Agg.AssetId, OrderSide.Sell, 100m)], Trades(plan, Schwab));   // AGG isn't in the model: sold, as before
        }

        [Fact]
        public void ACurrencyLineIsTheRemainderAndItsWeightTheMinimum()
        {
            // The model is SPY 60%, AGG 40%, and the dollar's line at 10%: the securities together may take only 90%, so each
            // is scaled down in proportion (54%, 36%) of the $1,000,000 pool; at least $100k stays in cash.
            var weights = Weights((Spy, 0.6m), (Agg, 0.4m), (Dollar, 0.1m));
            Assert.Equal(0.1m, Rebalancing.MinimumsOf(weights, new[] { Dollar, Spy, Agg }.ToDictionary(asset => asset.AssetId))["USD"]);

            var plan = Plan(weights, [Position(Schwab, Dollar, 1_000_000m)]);
            Assert.Equal(new[] { (Spy.AssetId, OrderSide.Buy, 1_080m), (Agg.AssetId, OrderSide.Buy, 3_600m) }.OrderBy(trade => trade.AssetId), Trades(plan, Schwab).OrderBy(trade => trade.AssetId));

            // Below the minimum's room the weights stand: SPY 50% and a 10% minimum leave 50% in cash.
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 1_000m)], Trades(Plan(Weights((Spy, 0.5m), (Dollar, 0.1m)), [Position(Schwab, Dollar, 1_000_000m)]), Schwab));
        }

        [Fact]
        public void AReserveAssetHoldsWhatTheStocksDontTake()
        {
            // model-rules.md rule 3a.  A personal index of SPY, its thermostat at half in stocks, AGG its reserve asset; Schwab
            // holds $1,000,000: SPY's target is $500k (1,000 shares), and the other $500k is held in AGG (5,000 shares).
            var plan = Plan(Weights((Spy, 1m)), [Position(Schwab, Dollar, 1_000_000m)], shares: new Dictionary<string, decimal?> { ["USD"] = 0.5m }, reserve: new ReserveAsset(Agg.AssetId));
            Assert.Equal(new[] { (Spy.AssetId, OrderSide.Buy, 1_000m), (Agg.AssetId, OrderSide.Buy, 5_000m) }.OrderBy(trade => trade.AssetId), Trades(plan, Schwab).OrderBy(trade => trade.AssetId));
            Assert.Empty(plan.Flags);
        }

        [Fact]
        public void SellingTheReservePaysForTheStocks()
        {
            // All in AGG ($1,000,000), no cash, the thermostat at half: half the AGG is sold, and its proceeds buy SPY.
            var plan = Plan(Weights((Spy, 1m)), [Position(Schwab, Agg, 10_000m)], shares: new Dictionary<string, decimal?> { ["USD"] = 0.5m }, reserve: new ReserveAsset(Agg.AssetId));
            Assert.Equal(new[] { (Spy.AssetId, OrderSide.Buy, 1_000m), (Agg.AssetId, OrderSide.Sell, 5_000m) }.OrderBy(trade => trade.AssetId), Trades(plan, Schwab).OrderBy(trade => trade.AssetId));
            Assert.Empty(plan.Flags);
        }

        [Fact]
        public void AtZeroEverythingIsInTheReserve()
        {
            // Founder, December 6: zero means fully in the reserve.  The SPY held is sold, and the whole pool goes to AGG.
            var plan = Plan(Weights((Spy, 1m)), [Position(Schwab, Spy, 1_000m), Position(Schwab, Dollar, 500_000m)], shares: new Dictionary<string, decimal?> { ["USD"] = 0m }, reserve: new ReserveAsset(Agg.AssetId));
            Assert.Equal(new[] { (Spy.AssetId, OrderSide.Sell, 1_000m), (Agg.AssetId, OrderSide.Buy, 10_000m) }.OrderBy(trade => trade.AssetId), Trades(plan, Schwab).OrderBy(trade => trade.AssetId));
        }

        [Fact]
        public void AReserveThatIsCashIsThePlainRemainder()
        {
            var withCash = Plan(Weights((Spy, 1m)), [Position(Schwab, Dollar, 1_000_000m)], shares: new Dictionary<string, decimal?> { ["USD"] = 0.5m }, reserve: new ReserveAsset(Dollar.AssetId));
            var without = Plan(Weights((Spy, 1m)), [Position(Schwab, Dollar, 1_000_000m)], shares: new Dictionary<string, decimal?> { ["USD"] = 0.5m });
            Assert.Equal(Trades(without, Schwab), Trades(withCash, Schwab));
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 1_000m)], Trades(withCash, Schwab));
        }

        [Fact]
        public void AReserveThatCantBeUsedStopsItsCurrencyAndSaysWhy()
        {
            var plan = Plan(Weights((Spy, 1m)), [Position(Schwab, Dollar, 1_000_000m)], shares: new Dictionary<string, decimal?> { ["USD"] = 0.5m }, reserve: new ReserveAsset(Agg.AssetId, "AGG: Play Money Brokerage doesn't offer the reserve asset, so nothing is traded; choose one it offers."));
            Assert.Empty(Trades(plan, Schwab));
            Assert.Equal(["AGG: Play Money Brokerage doesn't offer the reserve asset, so nothing is traded; choose one it offers."], plan.Flags);
        }

        [Fact]
        public void TheReserveMustBeUnrestrictedAndOfferedByTheTradingBroker()
        {
            var symbols = new[] { (Agg.AssetId, ("Ticker", "AGG")), (Dollar.AssetId, ("Currency", "USD")) }.ToLookup(item => item.AssetId, item => item.Item2);
            var names = new Dictionary<Guid, string> { [Agg.AssetId] = "AGG" };
            var offering = ("Play Money Brokerage", Dollar.AssetId, (IReadOnlySet<Guid>)new HashSet<Guid> { Agg.AssetId });
            var notOffering = ("Play Money Brokerage", Dollar.AssetId, (IReadOnlySet<Guid>)new HashSet<Guid>());

            Assert.Null(Rebalancing.ReserveOf(Agg.AssetId, null, symbols, offering, names).Problem);
            Assert.Null(Rebalancing.ReserveOf(Dollar.AssetId, null, symbols, notOffering, names).Problem);   // the settlement asset is always offered
            Assert.Null(Rebalancing.ReserveOf(Agg.AssetId, null, symbols, null, names).Problem);   // no trading broker yet: the rebalance flags that itself
            Assert.Equal("AGG: Play Money Brokerage doesn't offer the reserve asset, so nothing is traded; choose one it offers.", Rebalancing.ReserveOf(Agg.AssetId, null, symbols, notOffering, names).Problem);
            Assert.Equal("AGG: the reserve asset is on the restricted list, so nothing is traded; choose another reserve asset.", Rebalancing.ReserveOf(Agg.AssetId, new HashSet<string> { Rebalancing.RestrictionKey("Ticker", "agg") }, symbols, offering, names).Problem);
        }

        [Fact]
        public void ACurrencyLineAloneNamesTheCurrencyAndSellsWhatTheModelDoesntName()
        {
            // The model is only the dollar's line: the dollar is the model's currency, so the AGG held there is sold.
            var plan = Plan(Weights((Dollar, 0m)), [Position(Schwab, Agg, 100m), Position(Schwab, Dollar, 10_000m)]);
            Assert.Equal([(Agg.AssetId, OrderSide.Sell, 100m)], Trades(plan, Schwab));
        }

        [Fact]
        public void ARestrictedSecurityIsNeverBoughtWhatIsHeldIsSoldAndItsWeightIsLeftToCash()
        {
            // The model is SPY 50%, MSFT 30%; MSFT is restricted.  Schwab holds 100 MSFT ($40k) and $460k: the pool is $500k.
            // MSFT's 30% is left to cash, not spread: SPY's target stays $250k (500 shares), and the 100 MSFT are sold.
            var symbols = new[] { (Msft.AssetId, ("Ticker", "MSFT")), (Spy.AssetId, ("Ticker", "SPY")) }.ToLookup(item => item.AssetId, item => item.Item2);
            var weights = Rebalancing.WithoutRestricted(Weights((Spy, 0.5m), (Msft, 0.3m)), new HashSet<string> { Rebalancing.RestrictionKey("Ticker", "msft") }, symbols);
            var plan = Plan(weights, [Position(Schwab, Msft, 100m), Position(Schwab, Dollar, 460_000m)]);

            Assert.Equal(0m, weights[Msft.AssetId]);
            Assert.Equal(new[] { (Spy.AssetId, OrderSide.Buy, 500m), (Msft.AssetId, OrderSide.Sell, 100m) }.OrderBy(trade => trade.AssetId), Trades(plan, Schwab));
            Assert.Same(weights, Rebalancing.WithoutRestricted(weights, null, symbols));   // nothing restricted: the weights as they are
        }

        [Fact]
        public void TheReadOnlyAccountCountsAsHeldAndTheTradableAccountBuysTheRest()
        {
            // model-rules.md §2: the 401(k) holds $300k of SPY, Schwab $200k of cash; the model is SPY 60%, AGG 40%.  The pool
            // is $500k: SPY's target is $300k, already held; AGG's is $200k, bought at Schwab.
            var plan = Plan(
                Weights((Spy, 0.6m), (Agg, 0.4m)),
                [Position(Ira, Spy, 600m), Position(Schwab, Dollar, 200_000m)]);

            Assert.Empty(plan.Flags);
            Assert.Equal([(Agg.AssetId, OrderSide.Buy, 2_000m)], Trades(plan, Schwab));
        }

        [Fact]
        public void TheFoundersCaseBuysTheShortfallInTheTradableAccount()
        {
            // USD|MSFT is 10%; the IRA already holds 5% of the $1,000,000 pool in MSFT ($50k, 125 shares): Schwab buys the other 5%.
            var plan = Plan(
                Weights((Msft, 0.10m)),
                [Position(Ira, Msft, 125m), Position(Ira, Dollar, 450_000m), Position(Schwab, Dollar, 500_000m)]);

            Assert.Equal([(Msft.AssetId, OrderSide.Buy, 125m)], Trades(plan, Schwab));
            Assert.Empty(plan.Flags);
        }

        [Fact]
        public void ASecurityTheModelDoesntNameIsSoldAndOneTheTradableAccountsCantSellIsFlagged()
        {
            // AGG isn't in the model: Schwab sells its 1,000 shares; the IRA's 500 can't be sold, so they're flagged.
            var plan = Plan(
                Weights((Spy, 0.5m)),
                [Position(Schwab, Agg, 1_000m), Position(Schwab, Dollar, 400_000m), Position(Ira, Agg, 500m)]);

            Assert.Equal(
                new[] { (Spy.AssetId, OrderSide.Buy, 550m), (Agg.AssetId, OrderSide.Sell, 1_000m) }.OrderBy(trade => trade.AssetId),
                Trades(plan, Schwab));   // the pool is $550k (the IRA's AGG counts): SPY's target is 550 shares, bought with what AGG raises
            Assert.Equal([$"USD|AGG: accounts that aren't traded hold more than its target, and the trading account can't sell enough to reach it."], plan.Flags);
        }

        [Fact]
        public void CashInAReadOnlyAccountCantBuyAnythingSoTheShortfallIsFlaggedAndTheRestIsBought()
        {
            // The pool is $1,000,000; SPY's target is $800k, but Schwab has only $300k: it buys $300k, and the rest is flagged.
            var plan = Plan(
                Weights((Spy, 0.8m)),
                [Position(Schwab, Dollar, 300_000m), Position(Ira, Dollar, 700_000m)]);

            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 600m)], Trades(plan, Schwab));
            Assert.Equal(["USD: the trading account hasn't the cash to reach every target."], plan.Flags);
        }

        [Fact]
        public void EachCurrencyIsItsOwnPoolAndNoRateIsConsulted()
        {
            // Dollars and Play Money in one account, one model naming both: each pool holds its own weights.  No rate is
            // given, and none is needed.
            var plan = Plan(
                Weights((Spy, 0.5m), (PlaySpy, 0.25m)),
                [Position(Schwab, Dollar, 100_000m), Position(Schwab, PlayMoney, 1_000_000m)]);

            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 100m), (PlaySpy.AssetId, OrderSide.Buy, 500m)], Trades(plan, Schwab).OrderBy(trade => trade.AssetId == Spy.AssetId ? 0 : 1));
            Assert.Empty(plan.Flags);
        }

        [Fact]
        public void ThePrimaryBrokerTradesAndEveryOtherAccountIsLeftAlone()
        {
            // Dollars at Schwab and Play Money at the Play Money broker (founder, December 2: the model trades through the
            // primary broker).  Schwab the primary: its dollars are traded; the Play Money account is left alone, and the
            // model's Play Money line is flagged rather than traded.
            var weights = Weights((Spy, 0.5m), (PlaySpy, 0.25m));
            var positions = new[] { Position(Schwab, Dollar, 100_000m), Position(Second, PlayMoney, 1_000_000m) };
            var schwab = Plan(weights, positions, primary: Schwab);
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 100m)], Trades(schwab, Schwab));
            Assert.Empty(Trades(schwab, Second));
            Assert.Equal(["PMD: the primary broker holds no PMD, so the model's PMD securities aren't traded."], schwab.Flags);

            // Switched to the Play Money broker: the reverse.  Schwab is left alone, whatever it holds.
            var playMoney = Plan(weights, positions, primary: Second);
            Assert.Empty(Trades(playMoney, Schwab));
            Assert.Equal([(PlaySpy.AssetId, OrderSide.Buy, 500m)], Trades(playMoney, Second));

            // Neither chosen: nothing is traded, and the person is asked to choose.
            var unchosen = Plan(weights, positions);
            Assert.All(unchosen.Accounts, account => Assert.Empty(account.Trades));
            Assert.Equal(
                ["PMD: the portfolio has more than one brokerage account; choose its primary broker to trade PMD.", "USD: the portfolio has more than one brokerage account; choose its primary broker to trade USD."],
                unchosen.Flags);
        }

        [Fact]
        public void ACurrencyTheModelNamesNothingInIsLeftAlone()
        {
            // A dollar-only model over an account of Play Money and PMD|SPY: nothing in Play Money is sold.
            var plan = Plan(
                Weights((Spy, 0.5m)),
                [Position(Schwab, Dollar, 100_000m), Position(Second, PlaySpy, 100m), Position(Second, PlayMoney, 50_000m)],
                primary: Schwab);

            Assert.Empty(Trades(plan, Second));
            Assert.Empty(plan.Flags);
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 100m)], Trades(plan, Schwab));
        }

        [Fact]
        public void ATradeSmallerThanTheBandIsSkippedAndOpenOrdersCountAsHeld()
        {
            // SPY's target is 600 shares of a $500,000 pool... held 601: a $500 trade, inside a 0.5% band ($2,500).
            Assert.Empty(Trades(Plan(Weights((Spy, 0.6m)), [Position(Schwab, Spy, 601m), Position(Schwab, Dollar, 199_500m)], band: 0.005m), Schwab));

            // 400 already on order: 200 more.
            var open = new Dictionary<Guid, IReadOnlyDictionary<Guid, decimal>> { [Schwab] = new Dictionary<Guid, decimal> { [Spy.AssetId] = 400m } };
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 200m)], Trades(Plan(Weights((Spy, 0.6m)), [Position(Schwab, Dollar, 500_000m)], open: open), Schwab));
        }

        [Fact]
        public void ThermostatSharesScaleEachCurrencyAndACurrencyWithoutOneWaits()
        {
            var weights = Weights((Spy, 1m), (PlaySpy, 1m));
            var positions = new[] { Position(Schwab, Dollar, 100_000m), Position(Schwab, PlayMoney, 100_000m) };
            var plan = Plan(weights, positions, shares: new Dictionary<string, decimal?> { ["USD"] = 0.5m, ["PMD"] = null });

            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 100m)], Trades(plan, Schwab));
            Assert.True(plan.For(Schwab).IsWaiting);
        }

        [Fact]
        public void ACurrencyWaitsForTodaysMarketPriceOfEverythingItMayTrade()
        {
            var stale = Plan(Weights((Spy, 0.5m)), [Position(Schwab, Dollar, 100_000m)], asOf: Monday.AddDays(-1));
            Assert.True(stale.For(Schwab).IsWaiting);
            Assert.Empty(Trades(stale, Schwab));

            // A read-only holding is valued at its last known price: yesterday's 401(k) price doesn't make it wait.
            var prices = new Dictionary<Guid, EffectivePrice> { [Agg.AssetId] = new EffectivePrice(Agg.AssetId, 100m, "USD", Monday.AddDays(-1), PriceSource.Market) };
            var plan = Plan(Weights((Spy, 0.5m)), [Position(Schwab, Dollar, 100_000m), Position(Ira, Agg, 1_000m)], extra: prices);
            Assert.False(plan.For(Schwab).IsWaiting);
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 200m)], Trades(plan, Schwab));   // the pool is $200k with the IRA's AGG
        }

        [Fact]
        public void TwoAccountsInOneCurrencyNeedAPrimaryAndTheOtherIsCounted()
        {
            // Schwab and the second account both hold dollars; the second also holds AGG, which the model doesn't name.
            var positions = new[] { Position(Schwab, Dollar, 400_000m), Position(Second, Dollar, 200_000m), Position(Second, Agg, 100m) };

            // No primary: neither trades, and the person is asked to choose.
            var unchosen = Plan(Weights((Spy, 0.5m)), positions);
            Assert.Empty(Trades(unchosen, Schwab));
            Assert.Empty(Trades(unchosen, Second));
            Assert.Equal(["USD: the portfolio has more than one brokerage account; choose its primary broker to trade USD."], unchosen.Flags);

            // Schwab the primary: it buys SPY's target of the whole $610,000 pool (610 shares); the second account is counted,
            // so its AGG, which Schwab can't sell, is flagged.
            var chosen = Plan(Weights((Spy, 0.5m)), positions, primary: Schwab);
            Assert.Equal([(Spy.AssetId, OrderSide.Buy, 610m)], Trades(chosen, Schwab));
            Assert.Empty(Trades(chosen, Second));
            Assert.Equal(["USD|AGG: accounts that aren't traded hold more than its target, and the trading account can't sell enough to reach it."], chosen.Flags);

            // A primary that doesn't hold the currency settles nothing.
            Assert.Equal(unchosen.Flags, Plan(Weights((Spy, 0.5m)), positions, primary: Ira).Flags);
        }

        [Fact]
        public void WeightsNeedNotAddUpToOneAndWhatTheCashCantBuyIsFlagged()
        {
            // 110% of a $100,000 pool (a margin account might carry it; a cash account can't): each buy is cut back in
            // proportion to the cash, and the rest is flagged.
            var plan = Plan(Weights((Spy, 0.7m), (Agg, 0.4m)), [Position(Schwab, Dollar, 100_000m)]);
            var trades = Trades(plan, Schwab);
            Assert.Equal([OrderSide.Buy, OrderSide.Buy], trades.Select(trade => trade.Side));
            Assert.InRange(trades.Sum(trade => trade.Quantity * Prices[trade.AssetId]), 99_000m, 100_000m);
            Assert.Equal(["USD: the trading account hasn't the cash to reach every target."], plan.Flags);
        }

        [Fact]
        public void TheTradingAccountIsThePrimaryBrokerWhenItHoldsTheCurrency()
        {
            // The primary broker: the one named, if tradable; else the only tradable account; else none.
            Assert.Equal(Schwab, Rebalancing.PrimaryBrokerOf([Schwab], null));
            Assert.Equal(Schwab, Rebalancing.PrimaryBrokerOf([Schwab], Ira));   // the IRA isn't tradable
            Assert.Equal(Second, Rebalancing.PrimaryBrokerOf([Schwab, Second], Second));
            Assert.Null(Rebalancing.PrimaryBrokerOf([Schwab, Second], null));
            Assert.Null(Rebalancing.PrimaryBrokerOf([], null));

            var held = new[] { Position(Schwab, Dollar, 1m), Position(Second, PlayMoney, 1m), Position(Ira, Dollar, 1m) };
            Assert.Equal(Schwab, Rebalancing.TradingAccountFor("USD", [Schwab], held, null).AccountId);
            Assert.Equal(Schwab, Rebalancing.TradingAccountFor("USD", [Schwab, Second], held, Schwab).AccountId);
            Assert.Null(Rebalancing.TradingAccountFor("PMD", [Schwab, Second], held, Schwab).AccountId);   // left alone
            Assert.Equal(Second, Rebalancing.TradingAccountFor("PMD", [Schwab, Second], held, Second).AccountId);
            Assert.Null(Rebalancing.TradingAccountFor("USD", [Schwab, Second], held, null).AccountId);
            Assert.NotNull(Rebalancing.TradingAccountFor("USD", [Schwab, Second], held, null).Problem);
        }

        private static PoolPlan Plan(
            IReadOnlyDictionary<Guid, decimal> weights,
            PositionState[] positions,
            decimal band = 0m,
            IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, decimal>>? open = null,
            IReadOnlyDictionary<string, decimal?>? shares = null,
            DateTimeOffset? asOf = null,
            IReadOnlyDictionary<Guid, EffectivePrice>? extra = null,
            Guid? primary = null,
            IReadOnlySet<Guid>? unweighted = null,
            ReserveAsset? reserve = null)
        {
            var effective = Prices
                .Select(item => new EffectivePrice(item.Key, item.Value, Currency(item.Key), asOf ?? Monday, PriceSource.Market))
                .Append(new EffectivePrice(Dollar.AssetId, 1m, "USD", Monday.AddDays(-30), PriceSource.Market))
                .Append(new EffectivePrice(PlayMoney.AssetId, 1m, "PMD", Monday.AddDays(-30), PriceSource.Market))
                .ToDictionary(price => price.AssetId);
            foreach (var (assetId, price) in extra ?? new Dictionary<Guid, EffectivePrice>())
            {
                effective[assetId] = price;
            }

            // The brokerage accounts are Schwab, and the second account when something is held in it: with Schwab alone, it is
            // the primary broker without being named.
            Guid[] tradable = positions.Any(position => position.AccountId == Second) ? [Schwab, Second] : [Schwab];
            var pool = new ModelPool(Guid.NewGuid(), Guid.NewGuid(), [Schwab, Second, Ira], tradable, primary);
            return Rebalancing.Plan(
                pool,
                weights,
                shares,
                positions,
                new[] { Dollar, PlayMoney, Spy, Agg, Msft, PlaySpy }.ToDictionary(asset => asset.AssetId),
                effective,
                new Dictionary<Guid, string> { [Spy.AssetId] = "SPY", [Agg.AssetId] = "AGG", [Msft.AssetId] = "MSFT", [PlaySpy.AssetId] = "SPY" },
                open ?? new Dictionary<Guid, IReadOnlyDictionary<Guid, decimal>>(),
                band,
                Rebalancing.StartOf(Rebalancing.TradingDay(Monday)),
                unweighted,
                reserve);
        }

        private static (Guid AssetId, OrderSide Side, decimal Quantity)[] Trades(PoolPlan plan, Guid accountId) =>
            plan.For(accountId).Trades.Select(trade => (trade.AssetId, trade.Side, trade.Quantity)).ToArray();

        private static Dictionary<Guid, decimal> Weights(params (AssetFact Asset, decimal Fraction)[] weights) =>
            weights.ToDictionary(weight => weight.Asset.AssetId, weight => weight.Fraction);

        private static string Currency(Guid assetId) => new[] { Dollar, PlayMoney, Spy, Agg, Msft, PlaySpy }.Single(asset => asset.AssetId == assetId).QuoteCurrency;

        private static AssetFact Asset(AssetType type, string currency) =>
            new AssetFact(new AssetDto { AssetId = Guid.NewGuid(), AssetType = type, QuoteCurrency = currency, QuantityFactor = 1m, PriceFactor = 1m });

        private static PositionState Position(Guid accountId, AssetFact asset, decimal quantity) =>
            new PositionState(accountId, asset.AssetId, asset.AssetType, asset.QuoteCurrency, 1m, 1m, quantity, null, false, Monday, 1);

        private static WeightFact Weight(Guid modelId, AssetFact asset, decimal? fraction) =>
            new WeightFact(new WeightDto { ModelId = modelId, AssetId = asset.AssetId, Fraction = fraction });
    }
}
