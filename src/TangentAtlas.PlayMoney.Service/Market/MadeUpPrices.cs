// <copyright file="MadeUpPrices.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Made-up prices that trade the way a real exchange's do (founder, December 11): each security trades at random moments,
    /// as often as its real trading would (a stock that trades billions of dollars a day several times a second, a thinly
    /// traded one every few minutes), and each trade moves its price by a random step sized to the time since its last trade
    /// and to its daily volatility.  A day's moves therefore look like that security's real ones, however often it trades.
    /// Prices are to the cent, so a small step can leave a price where it was, as a real print often does.  They are for show
    /// only and are labelled simulated.
    /// </summary>
    /// <remarks>
    /// Trades arrive as a Poisson process: the time to a security's next trade is drawn from an exponential distribution with
    /// its rate.  Only a security whose next trade has come moves, so the cost of a tick is one comparison per security plus
    /// one random step per trade.
    /// </remarks>
    /// <param name="random">The random numbers.</param>
    /// <param name="dayLength">The length of the simulated day.</param>
    /// <param name="defaultDailyVolatility">The daily volatility of a security without enough history.</param>
    /// <param name="defaultTradesPerSecond">How often a security trades when its volume isn't known.</param>
    public sealed class MadeUpPrices(Random random, TimeSpan dayLength, double defaultDailyVolatility, double defaultTradesPerSecond = 0.5)
    {
        private readonly Dictionary<string, (DateTimeOffset Last, DateTimeOffset Next)> trades = new(StringComparer.Ordinal);

        private IReadOnlyDictionary<string, double> volatilities = new Dictionary<string, double>();

        private IReadOnlyDictionary<string, double> rates = new Dictionary<string, double>();

        /// <summary>
        /// The rates of trading a set of average daily dollar volumes gives: the day's trades (its dollar volume over the
        /// average trade's value) spread over the trading day, at most a screen's number of updates a second.
        /// </summary>
        /// <param name="dollarVolumes">Each security's average daily dollar volume.</param>
        /// <param name="averageTradeValue">The value of an average trade, in dollars.</param>
        /// <param name="session">The length of the exchange's trading day.</param>
        /// <param name="maximumTradesPerSecond">The most updates a second a quote screen shows of one security.</param>
        /// <returns>The rates, in trades a second, by security.</returns>
        public static IReadOnlyDictionary<string, double> TradeRates(IReadOnlyDictionary<string, double> dollarVolumes, double averageTradeValue, TimeSpan session, double maximumTradesPerSecond)
        {
            ArgumentNullException.ThrowIfNull(dollarVolumes);
            var rates = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var (securityId, dollars) in dollarVolumes)
            {
                if (dollars > 0)
                {
                    rates[securityId] = Math.Min(maximumTradesPerSecond, dollars / averageTradeValue / session.TotalSeconds);
                }
            }

            return rates;
        }

        /// <summary>Sets each security's daily volatility (once a day).</summary>
        /// <param name="daily">The volatilities, by security.</param>
        public void SetVolatilities(IReadOnlyDictionary<string, double> daily) => this.volatilities = daily ?? throw new ArgumentNullException(nameof(daily));

        /// <summary>Sets how often each security trades, in trades a second (once a day, from its volume).</summary>
        /// <param name="perSecond">The rates, by security.</param>
        public void SetTradeRates(IReadOnlyDictionary<string, double> perSecond) => this.rates = perSecond ?? throw new ArgumentNullException(nameof(perSecond));

        /// <summary>Trades each security whose next trade has come.</summary>
        /// <param name="lasts">The last prices.</param>
        /// <param name="now">The time now.</param>
        /// <param name="opened">When prices began moving today: a security's first trade of the day is sized from then.</param>
        /// <returns>The prices that changed, to the cent, never below a cent.</returns>
        public IReadOnlyList<KeyValuePair<string, decimal>> Advance(IEnumerable<KeyValuePair<string, decimal>> lasts, DateTimeOffset now, DateTimeOffset opened)
        {
            ArgumentNullException.ThrowIfNull(lasts);
            var moved = new List<KeyValuePair<string, decimal>>();
            foreach (var (securityId, last) in lasts)
            {
                if (!this.trades.TryGetValue(securityId, out var trade) || trade.Last < opened)
                {
                    // The day's first: it trades first a random while after the open, its step sized from the open.
                    trade = (opened, opened + this.Gap(securityId));
                }

                if (trade.Next > now)
                {
                    this.trades[securityId] = trade;
                    continue;
                }

                var next = this.Step(securityId, last, now - trade.Last);
                this.trades[securityId] = (now, now + this.Gap(securityId));
                if (next != last)
                {
                    moved.Add(new KeyValuePair<string, decimal>(securityId, next));
                }
            }

            return moved;
        }

        /// <summary>One trade's price: a random step from the last, sized to the time since the last trade.</summary>
        private decimal Step(string securityId, decimal last, TimeSpan elapsed)
        {
            var share = Math.Sqrt(Math.Max(0.0, elapsed / dayLength));
            var sigma = (this.volatilities.TryGetValue(securityId, out var daily) ? daily : defaultDailyVolatility) * share;
            var step = Math.Exp((sigma * this.Normal()) - (sigma * sigma / 2));
            return Math.Max(0.01m, Math.Round(last * (decimal)step, 2, MidpointRounding.ToEven));
        }

        /// <summary>The time to a security's next trade: exponential, at its rate.</summary>
        private TimeSpan Gap(string securityId)
        {
            var rate = this.rates.TryGetValue(securityId, out var known) ? known : defaultTradesPerSecond;
            return TimeSpan.FromSeconds(-Math.Log(1.0 - random.NextDouble()) / Math.Max(rate, 1e-6));
        }

        private double Normal()
        {
            // Box-Muller: two uniform numbers make one normal one.
            var u = 1.0 - random.NextDouble();
            var v = random.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v);
        }
    }
}
