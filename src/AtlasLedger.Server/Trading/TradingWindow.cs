// <copyright file="TradingWindow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Server.Jobs;

    /// <summary>
    /// The trading window: from the market-on-close sweep (fifteen minutes before the close) to the close, on a market day,
    /// in New York.  Orders go out only while it is open and the trading switch is on.
    /// </summary>
    public static class TradingWindow
    {
        /// <summary>How long before the close the window opens.</summary>
        public static readonly TimeSpan BeforeClose = TimeSpan.FromMinutes(15);

        /// <summary>The market day a time falls on, in New York.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The day.</returns>
        public static DateOnly DayOf(DateTimeOffset now) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime);

        /// <summary>The start of a day in New York.</summary>
        /// <param name="day">The day.</param>
        /// <returns>Its midnight.</returns>
        public static DateTimeOffset StartOf(DateOnly day)
        {
            var local = day.ToDateTime(TimeOnly.MinValue);
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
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
