// <copyright file="ThermostatTests.cs" company="Tangent Atlas">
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
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// The thermostat: a personal index puts in stocks the largest share whose blend with its reserve asset runs at or under
    /// its volatility target; with cash as the reserve, the target over the stocks' measured volatility, at most all of it.
    /// </summary>
    public sealed class ThermostatTests
    {
        private static readonly Guid ModelId = Guid.NewGuid();

        private static readonly Guid Spy = Guid.NewGuid();

        private static readonly Guid Qqq = Guid.NewGuid();

        private static readonly Guid Dollar = Guid.NewGuid();

        private static readonly Guid Bills = Guid.NewGuid();

        private static readonly Guid PortfolioId = Guid.NewGuid();

        private static readonly Guid LongBonds = Guid.NewGuid();

        private static readonly DateOnly Start = new(2026, 9, 1);

        [Fact]
        public void TheShareIsTheTargetOverTheMeasuredVolatility()
        {
            var prices = Zigzag(100m, 0.02m, 30);
            var share = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", prices));

            var expected = Thermostat.VolatilityOf(Returns(prices)[^21..]);
            Assert.Null(share.Reason);
            Assert.Equal(Math.Round((decimal)expected, 6), share.Volatility);
            Assert.Equal(Math.Round(0.15m / (decimal)expected, 6, MidpointRounding.ToZero), share.Share);
            Assert.InRange(share.Share!.Value, 0.01m, 0.99m);
            Assert.Equal(Start.AddDays(29), share.Through);
        }

        [Fact]
        public void ACalmMixIsFullyInvested()
        {
            var share = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", Zigzag(100m, 0.001m, 30)));

            Assert.Equal(1m, share.Share);
        }

        [Fact]
        public void FewerReturnsThanTheWindowAreMeasuredAsTheyAre()
        {
            var share = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", Zigzag(100m, 0.02m, 10)));

            Assert.Null(share.Reason);
            Assert.InRange(share.Share!.Value, 0.01m, 0.99m);
            Assert.Equal(Start.AddDays(9), share.Through);
        }

        [Fact]
        public void OneReturnIsTooFewToMeasure()
        {
            var share = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", Zigzag(100m, 0.02m, 2)));

            Assert.Null(share.Share);
            Assert.Contains("needs 2 daily returns", share.Reason, StringComparison.Ordinal);
        }

        [Fact]
        public void ASplitIsNotADrop()
        {
            var prices = Zigzag(100m, 0.02m, 30);
            var split = prices.Select((price, index) => index >= 25 ? price / 2m : price).ToArray();
            var plain = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", prices));
            var halved = Measure(
                Model(0.15m),
                [Weight(Spy, 1m)],
                Closes("SPY", split),
                splits: [new SplitFact(new Split { Scheme = SymbolScheme.Ticker, Code = "SPY", Date = Start.AddDays(25), Ratio = 2m, AsOf = DateTimeOffset.UtcNow })]);

            Assert.Equal(plain.Share, halved.Share);
        }

        [Fact]
        public void ADividendIsNotADrop()
        {
            var prices = Zigzag(100m, 0.02m, 30);
            var paid = prices.Select((price, index) => index >= 25 ? price - 1m : price).ToArray();
            var dividend = new DividendFact(new Dividend { Scheme = SymbolScheme.Ticker, Code = "SPY", Currency = "USD", ExDate = Start.AddDays(25), Amount = 1m, AsOf = DateTimeOffset.UtcNow });
            var withDividend = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", paid), dividends: [dividend]);
            var without = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", paid));

            // Counted, the dividend leaves the day's return near the others; uncounted it would look like a 1% drop.
            Assert.NotEqual(without.Volatility, withDividend.Volatility);
            Assert.InRange(Math.Abs(withDividend.Volatility!.Value - Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", prices)).Volatility!.Value), 0m, 0.01m);
        }

        [Fact]
        public void TwoHoldingsThatOffsetEachOtherAreCalm()
        {
            var up = Zigzag(100m, 0.02m, 30);
            var down = Zigzag(100m, -0.02m, 30);
            var share = Measure(Model(0.15m), [Weight(Spy, 0.5m), Weight(Qqq, 0.5m)], Closes("SPY", up).Concat(Closes("QQQ", down)));

            Assert.Equal(1m, share.Share);
        }

        [Fact]
        public void CashInTheWeightsIsLeftOutOfTheMix()
        {
            var prices = Zigzag(100m, 0.02m, 30);
            var alone = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", prices));
            var withCash = Measure(Model(0.15m), [Weight(Spy, 0.6m), Weight(Dollar, 0.4m)], Closes("SPY", prices));

            Assert.Equal(alone.Share, withCash.Share);
        }

        [Fact]
        public void ATargetOfZeroIsAllInTheReserveWhateverWasMeasured()
        {
            var share = Measure(Model(0m), [Weight(Spy, 1m)], Closes("SPY", Zigzag(100m, 0.02m, 30)));

            Assert.Equal(0m, share.Share);
            Assert.Null(share.Reason);
        }

        [Fact]
        public void WithCashAsTheReserveTheBlendIsTheTargetOverTheStocksVolatility()
        {
            Assert.Equal(Thermostat.ShareFor(0.15m, 0.30d), Thermostat.ShareFor(0.15m, 0.30d, 0d, 0d));
            Assert.Equal(0.5m, Thermostat.ShareFor(0.15m, 0.30d, 0d, double.NaN));
        }

        [Fact]
        public void AReserveThatMovesTakesItsShareOfTheTarget()
        {
            // Stocks at 30%, a reserve at 5% that moves independently: at s stocks the blend's variance is
            // 0.09s² + 0.0025(1 − s)², which is 0.0225 at s ≈ 0.4928, a little under the 0.5 cash would allow.
            var share = Thermostat.ShareFor(0.15m, 0.30d, 0.05d, 0d)!.Value;
            Assert.InRange(share, 0.4927m, 0.4929m);
            var blend = Math.Sqrt((0.09d * (double)share * (double)share) + (0.0025d * (1d - (double)share) * (1d - (double)share)));
            Assert.InRange(blend, 0.1499d, 0.1500d);

            // Moving against the stocks, the same reserve lets more into stocks than cash would.
            Assert.True(Thermostat.ShareFor(0.15m, 0.30d, 0.05d, -0.8d) > 0.5m);
        }

        [Fact]
        public void AReserveThatMovesMoreThanTheTargetCanMakeItUnreachable()
        {
            // A reserve at 20%, moving with the stocks: no blend gets down to 10%.
            Assert.Null(Thermostat.ShareFor(0.10m, 0.30d, 0.20d, 0.9d));

            // A target the stocks alone meet is all in stocks, whatever the reserve does.
            Assert.Equal(1m, Thermostat.ShareFor(0.40m, 0.30d, 0.20d, 0.9d));
        }

        [Fact]
        public void ACalmReserveSecurityIsMeasuredBesideTheStocks()
        {
            var stocks = Zigzag(100m, 0.02m, 30);
            var bills = Zigzag(100m, 0.0001m, 30);
            var cash = Measure(Model(0.15m), [Weight(Spy, 1m)], Closes("SPY", stocks));
            var share = Measure(Model(0.15m, Bills), [Weight(Spy, 1m)], Closes("SPY", stocks).Concat(Closes("BIL", bills)));

            Assert.Null(share.Reason);
            Assert.False(share.IsUnreachable);
            Assert.Equal(cash.Volatility, share.Volatility);
            Assert.InRange(share.ReserveVolatility!.Value, 0.0001m, 0.01m);
            Assert.NotNull(share.Correlation);
            Assert.InRange(share.Share!.Value, cash.Share!.Value - 0.01m, cash.Share!.Value + 0.01m);
        }

        [Fact]
        public void AVolatileReserveThatCantMeetTheTargetSaysSo()
        {
            var stocks = Zigzag(100m, 0.02m, 30);
            var longBonds = Zigzag(100m, 0.015m, 30);   // about 24% a year, moving with the stocks
            var share = Measure(Model(0.05m, LongBonds), [Weight(Spy, 1m)], Closes("SPY", stocks).Concat(Closes("TLT", longBonds)));

            Assert.Null(share.Share);
            Assert.True(share.IsUnreachable);
            Assert.StartsWith("No blend of its stocks and TLT, its reserve asset, runs at or under its 5% target", share.Reason, StringComparison.Ordinal);
        }

        [Fact]
        public void AReserveWithoutHistoryWaits()
        {
            var share = Measure(Model(0.15m, LongBonds), [Weight(Spy, 1m)], Closes("SPY", Zigzag(100m, 0.02m, 30)));

            Assert.Null(share.Share);
            Assert.False(share.IsUnreachable);
            Assert.Contains("and of TLT, its reserve asset", share.Reason, StringComparison.Ordinal);
        }

        [Fact]
        public void TheShareHeldStaysUntilTheMeasureIsMoreThanTwoPointsFromIt()
        {
            // §20: the measure against the pool's share in stocks now, $600,000 of $1,000,000.  Nothing is remembered.
            var measure = new InvestedShare(PortfolioId, "USD", 0.615m, 0.24m, Start, null, 0m, null, false);
            Assert.Equal((0.60m, false), Decided(InvestedShareRule.Decide(measure, 1_000_000m, 600_000m, false)));
            Assert.Equal((0.625m, true), Decided(InvestedShareRule.Decide(measure with { Share = 0.625m }, 1_000_000m, 600_000m, false)));
            Assert.Equal((0.99m, false), Decided(InvestedShareRule.Decide(measure with { Share = 1m }, 1_000_000m, 990_000m, false)));

            // On a rebalance day every holding trades, at the share held; with nothing in the pool, at the measure.
            Assert.Equal((0.60m, true), Decided(InvestedShareRule.Decide(measure, 1_000_000m, 600_000m, true)));
            Assert.Equal((0.615m, true), Decided(InvestedShareRule.Decide(measure, 0m, 0m, false)));
            Assert.Null(InvestedShareRule.Decide(measure with { Share = null }, 1_000_000m, 600_000m, false).Share);

            static (decimal?, bool) Decided(InvestedShare share) => (share.Share, share.TradeAll);
        }

        [Fact]
        public void AtTheRunTheDaysPricesStandInForItsClosesOnlyWhenEveryHoldingHasOne()
        {
            // SPY up and down 1% a day through yesterday; today it has fallen 8% by the run.
            var closes = Closes("SPY", Zigzag(100m, 0.01m, 30)).ToArray();
            var today = Start.AddDays(30);
            var run = MarketCalendar.CloseTime(today).AddMinutes(-5);
            var due = new RunDue(PortfolioId, "USD", today);
            var spy = new IndexMember(PortfolioId, ModelId, "1", "SPY", "SPY", 1, 1m, "USD", Spy);
            server::AtlasLedger.Server.Holdings.EffectivePrice Price(Guid assetId, decimal price, int minutesOld) => new(assetId, price, "USD", run.AddMinutes(-minutesOld), PriceSource.Market);
            server::AtlasLedger.Server.Holdings.PositionState[] held = [new(Guid.NewGuid(), Qqq, AssetType.Fund, "USD", 1m, 1m, 10m, null, false, run, 1)];
            var prices = DayPrices.Of(due, [spy], [], [], Symbols(), [Price(Spy, closes[^1].Close * 0.92m, 15)])!;

            var before = InvestedShares.Measure(PortfolioId, "USD", 0.15m, [("SPY", 1m)], null, closes, [], []);
            var atTheRun = InvestedShares.Measure(PortfolioId, "USD", 0.15m, [("SPY", 1m)], null, InvestedShares.WithDayPrices(closes, [prices]), [], []);
            Assert.Equal((today.AddDays(-1), today), (before.Through, atTheRun.Through));
            Assert.True(atTheRun.Share < before.Share - 0.1m);

            // The same as if the day had closed at those prices; and once its closes are published, they are what is measured.
            var closed = closes.Concat([new ClosingPriceFact(new ClosingPrice { Scheme = SymbolScheme.Ticker, Code = "SPY", Currency = "USD", Date = today, Close = closes[^1].Close * 0.92m, AsOf = run })]).ToArray();
            Assert.Equal(atTheRun, InvestedShares.Measure(PortfolioId, "USD", 0.15m, [("SPY", 1m)], null, closed, [], []));
            Assert.Equal(closed.Length, InvestedShares.WithDayPrices(closed, [prices]).Count);

            // A price stands in whatever its time; with a holding, a member or the reserve without one, the day isn't measured.
            Assert.Equal(100m, DayPrices.Of(due, [spy], [], [], Symbols(), [Price(Spy, 100m, 240)])!.Closes.Single().Close);
            Assert.Null(DayPrices.Of(due, [spy], [], held, Symbols(), [Price(Spy, 100m, 15)]));
            Assert.Null(DayPrices.Of(due, [spy], Assets().Where(asset => asset.AssetId == Bills), [], Symbols(), [Price(Spy, 100m, 15)]));
            Assert.Equal(["QQQ", "SPY"], DayPrices.Of(due, [spy], [], held, Symbols(), [Price(Spy, 100m, 15), Price(Qqq, 50m, 15)])!.Closes.Select(close => close.Code).Order());
        }

        [Fact]
        public void TheMeasureIsOfTheStocksHeldNotTheWeights()
        {
            // SPY moves 2% a day, a calm fund a tenth of that.  The weights say half each; the pool holds only SPY.
            var spy = Zigzag(100m, 0.02m, 30);
            var calm = Zigzag(100m, 0.002m, 30);
            var closes = Closes("SPY", spy).Concat(Closes("CALM", calm)).ToArray();
            var weights = new[] { ("SPY", 0.5m), ("CALM", 0.5m) };
            var byWeights = InvestedShares.Measure(PortfolioId, "USD", 0.15m, weights, null, closes, [], []);
            IReadOnlyList<(DateOnly, decimal)> bought = [(Start, 1_000m)];
            var byHoldings = InvestedShares.Measure(PortfolioId, "USD", 0.15m, weights, null, closes, [], [], [("SPY", bought)]);

            Assert.InRange(byHoldings.Volatility!.Value, 0.30m, 0.34m);    // SPY's own
            Assert.True(byWeights.Volatility < 0.2m);
            Assert.True(byHoldings.Share < byWeights.Share);
        }

        [Fact]
        public void ThePreviewHoldsTheTargetAndFullyInvestedIsTheMixItself()
        {
            var prices = Zigzag(100m, 0.02m, 300);
            var history = new TickerHistory("SPY", prices.Select((price, index) => (Start.AddDays(index), price)).ToDictionary(), new Dictionary<DateOnly, decimal>(), new Dictionary<DateOnly, decimal>());
            var rates = new Dictionary<DateOnly, decimal> { [Start] = 0.04m };

            // Fully invested: every day's return is SPY's, and the end is the compounded returns on the start.
            var full = Preview.Run([(history, 100m)], null, 21, rates, Start.AddDays(40), 1_000_000m);
            var returns = Returns(prices).Skip(39).ToArray();
            Assert.Null(full.Problem);
            Assert.Equal(1m, full.AverageInvested);
            Assert.Equal(returns.Length, full.Figures.Returns);
            var compounded = 1_000_000m * (decimal)returns.Aggregate(1d, (product, item) => product * (1d + item));
            Assert.InRange(full.EndingValue!.Value, compounded - 100m, compounded + 100m);   // whole shares leave under a share in cash

            // At 15%: the share is the target over SPY's (steady) volatility, so the preview runs at 15%.
            var held = Preview.Run([(history, 100m)], 0.15m, 21, rates, Start.AddDays(40), 1_000_000m);
            Assert.InRange(held.Figures.Volatility!.Value, 0.14m, 0.155m);   // the window's mix of up and down days shifts the measure, and the share drifts inside its two-point band
            Assert.InRange(held.AverageInvested!.Value, 0.4m, 0.6m);
            Assert.NotEqual(full.EndingValue, held.EndingValue);

            // A target above SPY's volatility is fully invested: the same as no target.
            var high = Preview.Run([(history, 100m)], 1m, 21, rates, Start.AddDays(40), 1_000_000m);
            Assert.InRange(high.EndingValue!.Value, full.EndingValue!.Value - 100m, full.EndingValue!.Value + 100m);   // bought a day later: a different leftover
        }

        [Fact]
        public void ThePreviewBlendsWithAReserveThatMovesAndShowsNothingWhenNoBlendCanReachTheTarget()
        {
            var stocks = Zigzag(100m, 0.02m, 80);
            var mix = Returns(stocks).Select((value, index) => (Start.AddDays(index + 1), value)).ToArray();
            var rates = new Dictionary<DateOnly, decimal> { [Start] = 0.04m };
            PreviewPeriod[] periods = [new PreviewPeriod(DateOnly.MinValue, new Dictionary<string, decimal> { ["MIX"] = 1m })];
            var series = new Dictionary<string, IReadOnlyDictionary<DateOnly, DailyBar>> { ["MIX"] = DailyBar.FromReturns(mix.ToDictionary(item => item.Item1, item => item.value)) };
            var cash = Preview.Run(periods, series, 0.15m, 21, rates, Start.AddDays(40), 1_000_000m);

            // A calm reserve that earns a little every day: about the same share in stocks as cash, and more at the end.
            var calm = mix.ToDictionary(item => item.Item1, _ => 0.0002d);
            var withBills = Preview.Run(periods, series, 0.15m, 21, rates, Start.AddDays(40), 1_000_000m, calm, "BIL");
            Assert.Null(withBills.Problem);
            Assert.InRange(withBills.AverageInvested!.Value, cash.AverageInvested!.Value - 0.01m, cash.AverageInvested!.Value + 0.01m);
            Assert.True(withBills.EndingValue > cash.EndingValue);

            // A reserve that moves with the stocks, about 24% a year: no blend gets to 5%, so there is no history.
            var wild = Returns(Zigzag(100m, 0.015m, 80)).Select((value, index) => (Start.AddDays(index + 1), value)).ToDictionary(item => item.Item1, item => item.value);
            var unreachable = Preview.Run(periods, series, 0.05m, 21, rates, Start.AddDays(40), 1_000_000m, wild, "TLT");
            Assert.Null(unreachable.EndingValue);
            Assert.StartsWith("No blend of the stocks and TLT runs at or under the target", unreachable.Problem, StringComparison.Ordinal);

            // Without a target nothing is blended: fully invested in the stocks, whatever the reserve.
            // (Only the leftover of whole shares, under a share's worth, sits in the reserve.)
            var plain = Preview.Run(periods, series, null, 21, rates, Start.AddDays(40), 1_000_000m).EndingValue!.Value;
            Assert.InRange(Preview.Run(periods, series, null, 21, rates, Start.AddDays(40), 1_000_000m, wild, "TLT").EndingValue!.Value, plain - 100m, plain + 100m);
        }

        [Fact]
        public void APortfolioThatDoesntMoveHasNoSharpeRatio()
        {
            // All in cash: no return any day, while the risk-free rate wobbles a hair.  Before December 8 this read −9,710.
            var returns = new double[30];
            var riskFree = Enumerable.Range(0, 30).Select(day => 0.00016 + (day % 2 == 0 ? 1e-9 : -1e-9)).ToArray();

            var still = Performance.Measure(returns, riskFree);
            Assert.Equal(0m, still.Volatility);
            Assert.Null(still.SharpeRatio);

            // Anything that moves still has one.
            var moving = Performance.Measure([.. Enumerable.Range(0, 30).Select(day => day % 2 == 0 ? 0.001 : -0.0005)], riskFree);
            Assert.NotNull(moving.SharpeRatio);
        }

        [Fact]
        public void ThePreviewNeedsAWindowOfHistoryBeforeItStarts()
        {
            var prices = Zigzag(100m, 0.02m, 30);
            var history = new TickerHistory("SPY", prices.Select((price, index) => (Start.AddDays(index), price)).ToDictionary(), new Dictionary<DateOnly, decimal>(), new Dictionary<DateOnly, decimal>());

            var result = Preview.Run([(history, 100m)], 0.15m, 21, new Dictionary<DateOnly, decimal>(), Start, 1_000_000m);

            // From the start asked for, the window comes first: invested at the 21st return's close (§20 measures through the
            // close it trades at), so the first return is the 22nd day's.
            Assert.Equal(Start.AddDays(22), result.From);
            Assert.Equal(8, result.Figures.Returns);
        }

        /// <summary>A personal index at a target, and the reserve asset of the portfolio it governs (none: its broker's cash).</summary>
        private static (IndexModelFact Index, Guid? Reserve) Model(decimal target, Guid? reserve = null) =>
            (new(new IndexModelDto { ModelId = ModelId, Companies = 1, IndexCode = "TA500", VolatilityTarget = target }), reserve);

        private static WeightFact Weight(Guid assetId, decimal fraction) =>
            new(new WeightDto { ModelId = ModelId, AssetId = assetId, Fraction = fraction });

        private static InvestedShare Measure((IndexModelFact Index, Guid? Reserve) model, IEnumerable<WeightFact> weights, IEnumerable<ClosingPriceFact> closes, IEnumerable<DividendFact>? dividends = null, IEnumerable<SplitFact>? splits = null)
        {
            // The members are the securities among the weights (cash is the reserve's, never a member), each by its ticker.
            var assets = Assets().ToDictionary(asset => asset.AssetId);
            var tickers = Symbols().Where(symbol => symbol.Scheme == SymbolScheme.Ticker).ToDictionary(symbol => symbol.NodeId, symbol => symbol.Code);
            var members = weights
                .Where(weight => assets[weight.AssetId].AssetType != AssetType.Cash && weight.AssetId != model.Reserve)
                .Select(weight => (tickers[weight.AssetId], weight.Fraction!.Value))
                .ToArray();
            var reserve = model.Reserve is { } reserveId && assets[reserveId].AssetType != AssetType.Cash ? tickers[reserveId] : null;
            return InvestedShares.Measure(PortfolioId, "USD", model.Index.VolatilityTarget, members, reserve, closes, dividends ?? [], splits ?? []);
        }

        private static AssetFact[] Assets() =>
        [
            new(new AssetDto { AssetId = Spy, AssetType = AssetType.Fund, QuoteCurrency = "USD", QuantityFactor = 1m, PriceFactor = 1m }),
            new(new AssetDto { AssetId = Qqq, AssetType = AssetType.Fund, QuoteCurrency = "USD", QuantityFactor = 1m, PriceFactor = 1m }),
            new(new AssetDto { AssetId = Dollar, AssetType = AssetType.Cash, QuoteCurrency = "USD", QuantityFactor = 1m, PriceFactor = 1m }),
            new(new AssetDto { AssetId = Bills, AssetType = AssetType.Fund, QuoteCurrency = "USD", QuantityFactor = 1m, PriceFactor = 1m }),
            new(new AssetDto { AssetId = LongBonds, AssetType = AssetType.Fund, QuoteCurrency = "USD", QuantityFactor = 1m, PriceFactor = 1m }),
        ];

        private static SymbolFact[] Symbols() =>
        [
            new(new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "SPY", Currency = "USD", NodeId = Spy }),
            new(new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "QQQ", Currency = "USD", NodeId = Qqq }),
            new(new SymbolDto { Scheme = SymbolScheme.Currency, Code = "USD", Currency = "USD", NodeId = Dollar }),
            new(new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "BIL", Currency = "USD", NodeId = Bills }),
            new(new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "TLT", Currency = "USD", NodeId = LongBonds }),
        ];

        private static IEnumerable<ClosingPriceFact> Closes(string ticker, IReadOnlyList<decimal> prices) =>
            prices.Select((price, index) => new ClosingPriceFact(new ClosingPrice { Scheme = SymbolScheme.Ticker, Code = ticker, Currency = "USD", Date = Start.AddDays(index), Close = price, AsOf = MarketCalendar.CloseTime(Start.AddDays(index)) }));

        /// <summary>Prices moving up and down by a fraction each day, alternately, from a start.</summary>
        private static decimal[] Zigzag(decimal start, decimal step, int count)
        {
            var prices = new decimal[count];
            prices[0] = start;
            for (var index = 1; index < count; index++)
            {
                prices[index] = Math.Round(prices[index - 1] * (index % 2 == 1 ? 1m + step : 1m - step), 6);
            }

            return prices;
        }

        private static double[] Returns(IReadOnlyList<decimal> prices) =>
            prices.Zip(prices.Skip(1), (before, after) => (double)(after / before) - 1d).ToArray();
    }
}
