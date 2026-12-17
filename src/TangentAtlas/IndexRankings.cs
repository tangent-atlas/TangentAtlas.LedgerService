// <copyright file="IndexRankings.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Which ranking is in force, and what each company in it weighs (founder, December 11: the website and the ledger agree
    /// at all times, from the same EODHD data by the same formulas, in one shared library).  A ranking takes effect at its
    /// rebalance, the close a week after its ranking day; until then the one before stays in force.  A company weighs its
    /// full market value at that close: the ranking day's value grown by its total returns from the ranking's trading day.
    /// </summary>
    public static class IndexRankings
    {
        /// <summary>A ranking's rebalance: the close a week after its ranking day (pre-registration §20).</summary>
        /// <param name="rankingDay">The ranking day.</param>
        /// <returns>The rebalance day.</returns>
        public static DateOnly RebalanceDayOf(DateOnly rankingDay) => rankingDay.AddDays(7);

        /// <summary>Whether a ranking is in effect by a moment: its rebalance has closed.</summary>
        /// <param name="rankingDay">The ranking's ranking day.</param>
        /// <param name="now">The moment.</param>
        /// <returns>True once the rebalance's close has passed.</returns>
        public static bool HasTakenEffect(DateOnly rankingDay, DateTimeOffset now) => MarketCalendar.CloseTime(RebalanceDayOf(rankingDay)) <= now;

        /// <summary>The ranking in force at a moment: the latest whose rebalance has closed.</summary>
        /// <typeparam name="T">The ranking.</typeparam>
        /// <param name="rankings">The rankings, any order.</param>
        /// <param name="rankingDay">A ranking's ranking day.</param>
        /// <param name="now">The moment.</param>
        /// <returns>The ranking, or the default before the first has taken effect.</returns>
        public static T? InForce<T>(IEnumerable<T> rankings, Func<T, DateOnly> rankingDay, DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(rankings);
            ArgumentNullException.ThrowIfNull(rankingDay);
            T? inForce = default;
            DateOnly? latest = null;
            foreach (var ranking in rankings)
            {
                var day = rankingDay(ranking);
                if (HasTakenEffect(day, now) && (latest is null || day > latest))
                {
                    (inForce, latest) = (ranking, day);
                }
            }

            return inForce;
        }

        /// <summary>
        /// The ranking traded by at a moment: the latest whose rebalance day has begun in New York.  On the rebalance day the
        /// orders sent before the close are filled at that close, the moment the ranking takes effect, so they are sized by the
        /// new ranking, not the one it replaces (December 17: trading by <see cref="InForce{T}"/> put the rebalance a trading
        /// day late, at the next close, unlike the forward test, which trades it at the rebalance's own close).
        /// </summary>
        /// <typeparam name="T">The ranking.</typeparam>
        /// <param name="rankings">The rankings, any order.</param>
        /// <param name="rankingDay">A ranking's ranking day.</param>
        /// <param name="now">The moment.</param>
        /// <returns>The ranking, or the default before the first rebalance day.</returns>
        public static T? TradedBy<T>(IEnumerable<T> rankings, Func<T, DateOnly> rankingDay, DateTimeOffset now)
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime);
            var endOfToday = MarketCalendar.CloseTime(today);
            return InForce(rankings, rankingDay, endOfToday > now ? endOfToday : now);
        }

        /// <summary>
        /// A company's value at its ranking's rebalance: its value on the ranking's trading day grown by its daily total returns
        /// after that close through the rebalance's (<see cref="IndexWeights.Growth"/>; none known yet, no growth).
        /// </summary>
        /// <param name="marketValue">Its full market value in the ranking.</param>
        /// <param name="returns">Its daily total returns, by day.</param>
        /// <param name="tradingDay">The day whose closes the ranking used.</param>
        /// <param name="rankingDay">The ranking day.</param>
        /// <returns>The value it is weighted by.</returns>
        public static decimal RebalanceValue(decimal marketValue, IReadOnlyDictionary<DateOnly, double> returns, DateOnly tradingDay, DateOnly rankingDay) =>
            marketValue * IndexWeights.Growth(returns, tradingDay, RebalanceDayOf(rankingDay));
    }
}
