// <copyright file="TradingWindow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// The trading window: from the market-on-close sweep (fifteen minutes before the close) to the close, on a market day,
    /// in New York.  Orders go out only while it is open and the trading switch is on.
    /// </summary>
    public static class TradingWindow
    {
        /// <summary>How long before the close the window opens.</summary>
        public static readonly TimeSpan BeforeClose = TimeSpan.FromMinutes(15);

        /// <summary>
        /// How far behind the market a price may be before it is stale: a delayed feed's fifteen minutes, and as long again
        /// for it to have missed some.
        /// </summary>
        public static readonly TimeSpan PriceAge = TimeSpan.FromMinutes(30);

        /// <summary>How often prices are looked at for having gone stale.</summary>
        public static readonly TimeSpan PriceCheck = TimeSpan.FromMinutes(5);

        /// <summary>The market day a time falls on, in New York.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The day.</returns>
        public static DateOnly DayOf(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime);

        /// <summary>The current market day on a day: the day itself if the market opens on it, else the last market day before.</summary>
        /// <param name="day">The day, in New York.</param>
        /// <returns>The market day.</returns>
        public static DateOnly MarketDayOf(DateOnly day) => MarketCalendar.IsMarketDay(day) ? day : MarketCalendar.PreviousMarketDay(day);

        /// <summary>The start of a day in New York.</summary>
        /// <param name="day">The day.</param>
        /// <returns>Its midnight.</returns>
        public static DateTimeOffset StartOf(DateOnly day)
        {
            var local = day.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
        }

        /// <summary>
        /// The time a price is from, or later, unless it is stale: half an hour behind the market, which stands still from one
        /// close to half an hour after the next open.  So last night's close is current overnight, on a weekend and on a holiday.
        /// It moves every five minutes (<see cref="PriceCheck"/>).
        /// </summary>
        /// <param name="now">The time.</param>
        /// <returns>The earliest a current price can be from.</returns>
        public static DateTimeOffset PricesSince(DateTimeOffset now)
        {
            var day = DayOf(now);
            var close = MarketCalendar.CloseTime(day);
            var open = StartOf(day) + new TimeSpan(9, 30, 0);
            if (!MarketCalendar.IsMarketDay(day) || now < open + PriceAge)
            {
                return MarketCalendar.CloseTime(MarketCalendar.PreviousMarketDay(day)) - PriceAge;
            }

            var market = now < close ? now : close;
            return new DateTimeOffset(market.UtcTicks - (market.UtcTicks % PriceCheck.Ticks), TimeSpan.Zero) - PriceAge;
        }

        /// <summary>
        /// Whether a rebalance day is due: it is today, and its run isn't over (December 14: measuring every holding to the share
        /// at the evening's prices showed holdings out of sync that the next run, a day later and at the band, would not trade).
        /// A broker whose prices are delayed runs past the close, so an open window keeps the day due.
        /// </summary>
        /// <param name="rebalanceDay">The rebalance day, if any.</param>
        /// <param name="window">The trading window.</param>
        /// <returns>True from midnight to the close on that day, in New York, and while the window is open.</returns>
        public static bool IsRebalanceDue(DateOnly? rebalanceDay, TradingWindowFact window)
        {
            ArgumentNullException.ThrowIfNull(window);
            return rebalanceDay is { } day && day == window.TradingDay && (window.IsOpen || window.Now < MarketCalendar.CloseTime(day));
        }

        /// <summary>Whether the window is open at a time.</summary>
        /// <param name="now">The time.</param>
        /// <returns>True from the sweep to the close on a market day.</returns>
        public static bool IsOpen(DateTimeOffset now)
        {
            var day = DayOf(now);
            var close = MarketCalendar.CloseTime(day);
            return MarketCalendar.IsMarketDay(day) && now >= close - BeforeClose && now < close;
        }

        /// <summary>The next time the window opens or closes.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The next opening or closing after it.</returns>
        public static DateTimeOffset NextChange(DateTimeOffset now)
        {
            for (var day = DayOf(now); ; day = day.AddDays(1))
            {
                if (!MarketCalendar.IsMarketDay(day))
                {
                    continue;
                }

                var close = MarketCalendar.CloseTime(day);
                if (now < close - BeforeClose)
                {
                    return close - BeforeClose;
                }

                if (now < close)
                {
                    return close;
                }
            }
        }
    }
}
