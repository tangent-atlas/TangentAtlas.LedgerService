// <copyright file="ThermostatPortfolio.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// A portfolio held as a real broker holds it, by pre-registration §20's rules, as the forward test holds it (its
    /// <c>forward/holdings.py</c>, line for line): whole shares bought and sold at the closing price, the nearest to the
    /// target and a tie to the even number; dividends paid in cash on their ex-date; splits applied to the shares held, a
    /// fraction left over paid in cash.  At each close the thermostat measures the stocks actually held over the last 21
    /// daily returns (dividends included); if its share differs from the share in stocks by more than two points, every
    /// holding is traded to the new share × its weight; otherwise the share is left where it drifted, and a holding is
    /// traded back only when it is more than 0.5% of the portfolio off its weight.  The SEC fee is paid on sales.  The rest
    /// is the reserve: cash earning nothing, or a security that moves (founder, December 7), held as a value earning its
    /// return.
    /// </summary>
    public sealed class ThermostatPortfolio
    {
        private readonly Dictionary<string, long> shares = new(StringComparer.Ordinal);

        private readonly List<double> sleeveReturns = [];

        private readonly List<double> reserveReturns = [];

        private readonly decimal? target;

        private readonly bool reserveMoves;

        private readonly int window;

        private Dictionary<string, double> weights;

        private double stocksAfter;

        /// <summary>Initializes a new instance of the <see cref="ThermostatPortfolio"/> class, all in the reserve.</summary>
        /// <param name="weights">The Constant Weight targets (any scale; taken as parts of the whole).</param>
        /// <param name="target">The volatility target; null for fully invested.</param>
        /// <param name="reserve">The value it starts with, all in the reserve.</param>
        /// <param name="reserveMoves">Whether the reserve is a security that moves (its returns count in the blend).</param>
        /// <param name="window">The thermostat's window of daily returns.</param>
        public ThermostatPortfolio(IReadOnlyDictionary<string, double> weights, decimal? target, double reserve, bool reserveMoves = false, int window = Thermostat.DefaultWindow)
        {
            ArgumentNullException.ThrowIfNull(weights);
            this.weights = Normalized(weights);
            this.target = target;
            this.Reserve = reserve;
            this.reserveMoves = reserveMoves;
            this.window = window < 2 ? Thermostat.DefaultWindow : window;
        }

        /// <summary>Gets what is held in the reserve (cash, dividends included).</summary>
        public double Reserve { get; private set; }

        /// <summary>Gets the whole shares held of each listing.</summary>
        public IReadOnlyDictionary<string, long> Shares => this.shares;

        /// <summary>Gets the share the thermostat measured at the last close (or the start); null before.</summary>
        public double? Measured { get; private set; }

        /// <summary>The nearest whole number of shares, a tie to the even number (the ledger's rule).</summary>
        /// <param name="shares">The shares.</param>
        /// <returns>The whole shares.</returns>
        public static long Whole(double shares) => (long)Math.Round(shares, MidpointRounding.ToEven);

        /// <summary>The stocks' value at closing prices.</summary>
        /// <param name="closes">Each listing's close.</param>
        /// <returns>The value.</returns>
        public double Stocks(IReadOnlyDictionary<string, double> closes)
        {
            ArgumentNullException.ThrowIfNull(closes);
            return this.shares.Sum(pair => pair.Value * closes[pair.Key]);
        }

        /// <summary>Its value at closing prices.</summary>
        /// <param name="closes">Each listing's close.</param>
        /// <returns>The value.</returns>
        public double Value(IReadOnlyDictionary<string, double> closes) => this.Reserve + this.Stocks(closes);

        /// <summary>The share in stocks at closing prices.</summary>
        /// <param name="closes">Each listing's close.</param>
        /// <returns>The share; zero when it is worth nothing.</returns>
        public double StockShare(IReadOnlyDictionary<string, double> closes)
        {
            var value = this.Value(closes);
            return value > 0d ? this.Stocks(closes) / value : 0d;
        }

        /// <summary>The returns before the start: the weights' mix (and the reserve's), as the forward test's warm-up gives them.</summary>
        /// <param name="sleeve">The stocks' daily returns, oldest first.</param>
        /// <param name="reserve">The reserve's, on the same days; null for cash.</param>
        public void Seed(IEnumerable<double> sleeve, IEnumerable<double>? reserve = null)
        {
            ArgumentNullException.ThrowIfNull(sleeve);
            var stocks = sleeve.ToArray();
            this.sleeveReturns.AddRange(stocks);
            this.reserveReturns.AddRange(reserve?.ToArray() ?? new double[stocks.Length]);
        }

        /// <summary>Invests at the thermostat's first reading.</summary>
        /// <param name="closes">Each listing's close.</param>
        /// <returns>False when no blend of stocks and reserve meets the target (nothing is traded).</returns>
        public bool Start(IReadOnlyDictionary<string, double> closes)
        {
            ArgumentNullException.ThrowIfNull(closes);
            var value = this.Value(closes);
            if (this.ShareNow() is not { } share)
            {
                return false;
            }

            this.Measured = share;
            this.TradeTo(this.weights.ToDictionary(pair => pair.Key, pair => value * share * pair.Value, StringComparer.Ordinal), closes);
            this.stocksAfter = this.Stocks(closes);
            return true;
        }

        /// <summary>
        /// A day's splits and dividends, before its close is traded: a split multiplies the shares held (a fraction left over
        /// is paid in cash at the close); a dividend is paid in cash on the shares held, on its ex-date.
        /// </summary>
        /// <param name="closes">Each listing's close.</param>
        /// <param name="dividends">Cash per share, by listing, on its ex-date.</param>
        /// <param name="splits">The shares after per share before, by listing, on the day it takes effect.</param>
        /// <returns>The dividends paid.</returns>
        public double CorporateActions(IReadOnlyDictionary<string, double> closes, IReadOnlyDictionary<string, double> dividends, IReadOnlyDictionary<string, double> splits)
        {
            ArgumentNullException.ThrowIfNull(closes);
            ArgumentNullException.ThrowIfNull(dividends);
            ArgumentNullException.ThrowIfNull(splits);
            foreach (var (code, ratio) in splits)
            {
                if (this.shares.TryGetValue(code, out var held))
                {
                    var after = held * ratio;
                    var kept = (long)Math.Floor(after + 1e-9);
                    this.Reserve += (after - kept) * closes[code];
                    if (kept == 0)
                    {
                        this.shares.Remove(code);
                    }
                    else
                    {
                        this.shares[code] = kept;
                    }
                }
            }

            var paid = dividends.Sum(pair => this.shares.GetValueOrDefault(pair.Key) * pair.Value);
            this.Reserve += paid;
            return paid;
        }

        /// <summary>One close: the corporate actions, the sleeve's return, then the thermostat and the weights are checked, and traded.</summary>
        /// <param name="closes">Each listing's close.</param>
        /// <param name="reserveReturn">The reserve's return today (zero for cash).</param>
        /// <param name="dividends">Cash per share, by listing, on its ex-date; null for none.</param>
        /// <param name="splits">Split ratios, by listing, on the day they take effect; null for none.</param>
        /// <returns>False when no blend of stocks and reserve meets the target (nothing is traded).</returns>
        public bool Close(IReadOnlyDictionary<string, double> closes, double reserveReturn = 0d, IReadOnlyDictionary<string, double>? dividends = null, IReadOnlyDictionary<string, double>? splits = null)
        {
            ArgumentNullException.ThrowIfNull(closes);
            this.Reserve *= 1d + reserveReturn;
            var paid = this.CorporateActions(closes, dividends ?? new Dictionary<string, double>(), splits ?? new Dictionary<string, double>());
            var stocks = this.Stocks(closes);
            var sleeve = this.stocksAfter != 0d ? ((stocks + paid) / this.stocksAfter) - 1d : 0d;
            this.sleeveReturns.Add(sleeve);
            this.reserveReturns.Add(reserveReturn);
            var value = this.Reserve + stocks;
            var current = value != 0d ? stocks / value : 0d;
            if (this.ShareNow() is not { } measured)
            {
                return false;
            }

            this.Measured = measured;
            var (share, tradeAll) = Thermostat.Settle(measured, current);
            if (tradeAll)
            {
                this.TradeTo(this.weights.ToDictionary(pair => pair.Key, pair => value * share * pair.Value, StringComparer.Ordinal), closes);
            }
            else
            {
                var off = this.weights
                    .Select(pair => (Code: pair.Key, Target: value * current * pair.Value))
                    .Where(item => Math.Abs((this.shares.GetValueOrDefault(item.Code) * closes[item.Code]) - item.Target) > (double)Thermostat.WeightBand * value)
                    .ToDictionary(item => item.Code, item => item.Target, StringComparer.Ordinal);
                if (off.Count > 0)
                {
                    var keep = this.shares.Where(pair => !off.ContainsKey(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value * closes[pair.Key], StringComparer.Ordinal);
                    foreach (var (code, amount) in off)
                    {
                        keep[code] = amount;
                    }

                    this.TradeTo(keep, closes);
                }
            }

            this.stocksAfter = this.Stocks(closes);
            return true;
        }

        /// <summary>New members and weights (market value at the rebalance close): every holding traded to its target at the share now in stocks.</summary>
        /// <param name="values">Each member's market value at the rebalance close.</param>
        /// <param name="closes">Each listing's close.</param>
        public void Rebalance(IReadOnlyDictionary<string, double> values, IReadOnlyDictionary<string, double> closes)
        {
            ArgumentNullException.ThrowIfNull(values);
            ArgumentNullException.ThrowIfNull(closes);
            this.weights = Normalized(values);
            var value = this.Value(closes);
            var share = value != 0d ? this.Stocks(closes) / value : 0d;
            this.TradeTo(this.weights.ToDictionary(pair => pair.Key, pair => value * share * pair.Value, StringComparer.Ordinal), closes);
            this.stocksAfter = this.Stocks(closes);
        }

        private static Dictionary<string, double> Normalized(IReadOnlyDictionary<string, double> values)
        {
            var total = values.Values.Sum();
            return values.ToDictionary(pair => pair.Key, pair => total > 0d ? pair.Value / total : 0d, StringComparer.Ordinal);
        }

        /// <summary>The thermostat's share from the last window of the stocks' returns (and the reserve's); null when no blend meets the target.</summary>
        private double? ShareNow()
        {
            if (this.target is not { } goal)
            {
                return 1d;
            }

            if (goal <= 0m)
            {
                return 0d;
            }

            var count = Math.Min(this.window, this.sleeveReturns.Count);
            var stocks = this.sleeveReturns.GetRange(this.sleeveReturns.Count - count, count);
            var volatility = Thermostat.VolatilityOf(stocks);
            if (!this.reserveMoves)
            {
                return !double.IsFinite(volatility) || volatility <= 0d ? 1d : Math.Min(1d, (double)goal / volatility);
            }

            var reserve = this.reserveReturns.GetRange(this.reserveReturns.Count - count, count);
            return Thermostat.ShareFor(goal, volatility, Thermostat.VolatilityOf(reserve), Thermostat.CorrelationOf(stocks, reserve)) is { } share ? (double)share : null;
        }

        private void TradeTo(Dictionary<string, double> targets, IReadOnlyDictionary<string, double> closes)
        {
            foreach (var code in this.shares.Keys.Union(targets.Keys).Order(StringComparer.Ordinal).ToArray())
            {
                var have = this.shares.GetValueOrDefault(code);
                var want = Whole(targets.GetValueOrDefault(code) / closes[code]);
                if (want < have)
                {
                    this.Reserve += (have - want) * closes[code] * (1d - (double)Thermostat.SaleFee);
                }
                else
                {
                    this.Reserve -= (want - have) * closes[code];
                }

                if (want > 0)
                {
                    this.shares[code] = want;
                }
                else
                {
                    this.shares.Remove(code);
                }
            }
        }
    }
}
