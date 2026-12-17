// <copyright file="MarketCalendar.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Shared by the ledger and the website (founder, December 11: both rank and trade by the same rules).  The NYSE's full-day holidays, as it publishes them (NYSE Group, December 23, 2025, for 2026 to 2028).  Extend the list
    /// when the next years are announced; a job marked for market days doesn't run on these days.  Early closings (1:00 pm)
    /// are not holidays: whatever is timed from the close moves with it, and a job scheduled by the clock after 1:00 pm still
    /// runs on them.
    /// </summary>
    public static class MarketCalendar
    {
        /// <summary>
        /// The last year the list covers: from that year on, the scheduler warns at start-up that the list needs extending.
        /// </summary>
        public const int LastYear = 2028;

        /// <summary>
        /// The holidays.
        /// </summary>
        public static readonly IReadOnlySet<DateOnly> Holidays = new HashSet<DateOnly>
        {
            new(2026, 1, 1), new(2026, 1, 19), new(2026, 2, 16), new(2026, 4, 3), new(2026, 5, 25), new(2026, 6, 19), new(2026, 7, 3), new(2026, 9, 7), new(2026, 11, 26), new(2026, 12, 25),
            new(2027, 1, 1), new(2027, 1, 18), new(2027, 2, 15), new(2027, 3, 26), new(2027, 5, 31), new(2027, 6, 18), new(2027, 7, 5), new(2027, 9, 6), new(2027, 11, 25), new(2027, 12, 24),
            new(2028, 1, 17), new(2028, 2, 21), new(2028, 4, 14), new(2028, 5, 29), new(2028, 6, 19), new(2028, 7, 4), new(2028, 9, 4), new(2028, 11, 23), new(2028, 12, 25),
        };

        /// <summary>
        /// The days the market closes at 1:00 pm, as the NYSE publishes them for the same years.
        /// </summary>
        public static readonly IReadOnlySet<DateOnly> EarlyCloses = new HashSet<DateOnly>
        {
            new(2026, 11, 27), new(2026, 12, 24), new(2027, 11, 26), new(2028, 7, 3), new(2028, 11, 24),
        };

        /// <summary>
        /// The time zone the market keeps.
        /// </summary>
        public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        /// <summary>
        /// Whether a day is a market day: a weekday that isn't a holiday.
        /// </summary>
        /// <param name="day">The day.</param>
        /// <returns>True if the market is open that day.</returns>
        public static bool IsMarketDay(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Holidays.Contains(day);

        /// <summary>
        /// The market day before a day.
        /// </summary>
        /// <param name="day">The day.</param>
        /// <returns>The last market day before it.</returns>
        public static DateOnly PreviousMarketDay(DateOnly day)
        {
            do
            {
                day = day.AddDays(-1);
            }
            while (!IsMarketDay(day));
            return day;
        }

        /// <summary>
        /// The latest market day whose closing prices should be published by now: today, once it is a market day and past
        /// <paramref name="publishedAfter"/> (New York time); otherwise the market day before.
        /// </summary>
        /// <param name="now">The time now.</param>
        /// <param name="publishedAfter">The time of day, in New York, after which a day's closes are expected.</param>
        /// <returns>The day.</returns>
        public static DateOnly LatestClosedDay(DateTimeOffset now, TimeOnly publishedAfter)
        {
            var local = TimeZoneInfo.ConvertTime(now, Zone);
            var today = DateOnly.FromDateTime(local.DateTime);
            return IsMarketDay(today) && TimeOnly.FromDateTime(local.DateTime) >= publishedAfter ? today : PreviousMarketDay(today);
        }

        /// <summary>
        /// The moment of a day's close: 4:00 pm in New York, or 1:00 pm on an early close.
        /// </summary>
        /// <param name="day">The day.</param>
        /// <returns>The time.</returns>
        public static DateTimeOffset CloseTime(DateOnly day)
        {
            var local = day.ToDateTime(new TimeOnly(EarlyCloses.Contains(day) ? 13 : 16, 0));
            return new DateTimeOffset(local, Zone.GetUtcOffset(local));
        }

        /// <summary>
        /// The market day a moment belongs to for filling at the close: the day itself, if it is a market day and before
        /// its close; otherwise the next market day.
        /// </summary>
        /// <param name="time">The moment.</param>
        /// <returns>The day whose close comes next.</returns>
        public static DateOnly NextCloseDay(DateTimeOffset time)
        {
            var local = TimeZoneInfo.ConvertTime(time, Zone);
            var day = DateOnly.FromDateTime(local.DateTime);
            if (IsMarketDay(day) && local < CloseTime(day))
            {
                return day;
            }

            do
            {
                day = day.AddDays(1);
            }
            while (!IsMarketDay(day));
            return day;
        }
    }
}
