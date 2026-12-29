// <copyright file="LeaderboardRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Accounting;
    using AtlasLedger.Server.Market;

    /// <summary>
    /// When a board is due, which days count, and who is where on it, apart from how any of it is kept.  A score is exactly what
    /// <see cref="Performance.Measure"/> says: no minimum number of days, and no place without a number.
    /// </summary>
    public static class LeaderboardRules
    {
        /// <summary>How many rows a page has.</summary>
        public const int PageSize = 100;

        /// <summary>How far back a change of place is counted from.</summary>
        public const int DaysInAWeek = 7;

        /// <summary>When a day's board is first posted, in New York: well after Play Money settles at 5:00 pm.</summary>
        private static readonly TimeOnly Evening = new(20, 0);

        /// <summary>When it is posted again and settled, the next morning, with the closes that came late.</summary>
        private static readonly TimeOnly Morning = new(9, 0);

        /// <summary>The board that should be up by now.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The latest close whose evening has come, and whether its morning has too.</returns>
        public static BoardDay Due(DateTimeOffset now)
        {
            var date = MarketCalendar.LatestClosedDay(now, Evening);
            return new BoardDay(date, TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone).DateTime >= date.AddDays(1).ToDateTime(Morning));
        }

        /// <summary>
        /// The days of a portfolio's history that count.  Its score starts at the first close after it was published, so the
        /// first return is the one from that close to the next: a day that was already under way, and might already have gone
        /// well, isn't in it.  A day whose risk-free rate isn't loaded waits until it is.
        /// </summary>
        /// <param name="publishedAt">When it was published.</param>
        /// <param name="history">Its history in Play Money; null if it has none.</param>
        /// <param name="through">The board's close.</param>
        /// <returns>The days, oldest first.</returns>
        public static IReadOnlyList<EntryDay> DaysThatCount(DateTimeOffset publishedAt, PortfolioHistory? history, DateOnly through) =>
            (history?.Days ?? [])
                .Where(day => day.Date <= through && MarketCalendar.CloseTime(MarketCalendar.PreviousMarketDay(day.Date)) >= publishedAt)
                .Where(day => day.Return != null && day.RiskFreeReturn != null)
                .Select(day => new EntryDay(day.Date, day.Return!.Value, day.RiskFreeReturn!.Value))
                .ToArray();

        /// <summary>
        /// Whether a day is written: a new one is, and one already there is replaced when its figures have changed while the
        /// vendor may still correct its closes (<see cref="StoredMarketHistorySource.RecentCloseDays"/>, the days the ledger asks
        /// for again).  After that it is settled.
        /// </summary>
        /// <param name="day">The day.</param>
        /// <param name="posted">The day as it is there already; null if it isn't.</param>
        /// <param name="board">The board being posted.</param>
        /// <returns>True to write it.</returns>
        public static bool Writes(EntryDay day, EntryDay? posted, BoardDay board)
        {
            ArgumentNullException.ThrowIfNull(day);
            ArgumentNullException.ThrowIfNull(board);
            return posted == null || (day != posted && day.Date >= board.Date.AddDays(-StoredMarketHistorySource.RecentCloseDays));
        }

        /// <summary>Scores an entry from its posted days, with the formula its own page uses.</summary>
        /// <param name="days">The days, oldest first.</param>
        /// <returns>The figures.</returns>
        public static PerformanceFigures Score(IReadOnlyCollection<EntryDay> days)
        {
            ArgumentNullException.ThrowIfNull(days);
            return Performance.Measure([.. days.Select(day => (double)day.Return)], [.. days.Select(day => (double)day.RiskFreeReturn)]);
        }

        /// <summary>Puts the entries in order and gives each its place.</summary>
        /// <param name="standings">Every entry.</param>
        /// <returns>The rows, best first; those with no score last.</returns>
        public static IReadOnlyList<LeaderboardRow> Rank(IReadOnlyCollection<Standing> standings)
        {
            ArgumentNullException.ThrowIfNull(standings);
            var places = Places(standings.Select(standing => standing.Figures.SharpeRatio));
            var placesBefore = Places(standings.Select(standing => standing.ScoreBefore));
            return
            [
                .. from standing in standings
                   let figures = standing.Figures
                   let rank = PlaceOf(figures.SharpeRatio, places)
                   orderby rank ?? int.MaxValue, figures.Returns descending, standing.Profile.DisplayName, standing.Profile.ProfileId
                   select new LeaderboardRow(
                       standing.Profile.ProfileId,
                       standing.Profile.DisplayName!,
                       standing.Profile.AvatarId,
                       rank,
                       PlaceOf(standing.ScoreBefore, placesBefore) - rank,
                       figures.SharpeRatio,
                       figures.TotalReturn,
                       figures.Volatility,
                       figures.MaximumDrawdown,
                       figures.Returns),
            ];
        }

        /// <summary>Each score's place: one more than how many scores are better, so equal scores share it.</summary>
        private static Dictionary<decimal, int> Places(IEnumerable<decimal?> scores)
        {
            var places = new Dictionary<decimal, int>();
            foreach (var (index, score) in scores.OfType<decimal>().OrderDescending().Index())
            {
                places.TryAdd(score, index + 1);
            }

            return places;
        }

        private static int? PlaceOf(decimal? score, Dictionary<decimal, int> places) => score is { } number ? places[number] : null;
    }
}
