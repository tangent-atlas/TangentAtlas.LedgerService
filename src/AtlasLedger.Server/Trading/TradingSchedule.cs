// <copyright file="TradingSchedule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Brokers;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Each broker's run and cutoff on a market day (state-machine design §15), from the settings (<see cref="BrokerOptions.Schedules"/>).
    /// </summary>
    public sealed class TradingSchedule
    {
        private readonly Dictionary<string, BrokerSchedule> schedules;

        /// <summary>Initializes a new instance of the <see cref="TradingSchedule"/> class.</summary>
        /// <param name="options">The broker settings.</param>
        public TradingSchedule(IOptions<BrokerOptions> options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.schedules = new Dictionary<string, BrokerSchedule>(options.Value.Schedules, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Where a broker's day stands.</summary>
        public enum Phase
        {
            /// <summary>Not a market day, or before the run.</summary>
            Closed,

            /// <summary>From the run to the cutoff: portfolios decide.</summary>
            Open,

            /// <summary>Past the cutoff on a market day: a portfolio that hasn't decided has missed the close.</summary>
            PastCutoff,
        }

        /// <summary>A broker's schedule.</summary>
        /// <param name="source">The broker.</param>
        /// <returns>Its schedule, or the default.</returns>
        public BrokerSchedule Of(EventSource source) => this.schedules.TryGetValue(source.ToString(), out var schedule) ? schedule : new BrokerSchedule();

        /// <summary>Where a broker's day stands at a time.</summary>
        /// <param name="source">The broker.</param>
        /// <param name="now">The time.</param>
        /// <returns>The phase, and the market day in New York.</returns>
        public (Phase Phase, DateOnly Day) PhaseOf(EventSource source, DateTimeOffset now)
        {
            var day = TradingWindow.DayOf(now);
            if (!MarketCalendar.IsMarketDay(day))
            {
                return (Phase.Closed, day);
            }

            var schedule = this.Of(source);
            var close = MarketCalendar.CloseTime(day);
            return now < close + schedule.Run ? (Phase.Closed, day) : now < close + schedule.Cutoff ? (Phase.Open, day) : (Phase.PastCutoff, day);
        }

        /// <summary>Whether any broker's window is open.</summary>
        /// <param name="now">The time.</param>
        /// <returns>True from a broker's run to its cutoff.</returns>
        public bool IsAnyOpen(DateTimeOffset now) => this.Schedules().Any(schedule => IsOpen(schedule, now));

        /// <summary>The brokers whose window is open.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The brokers between their run and their cutoff.</returns>
        public IReadOnlyList<EventSource> OpenAt(DateTimeOffset now) => [.. Enum.GetValues<EventSource>().Where(source => this.PhaseOf(source, now).Phase == Phase.Open)];

        /// <summary>The next run or cutoff of any broker after a time: when the rules must look again.</summary>
        /// <param name="now">The time.</param>
        /// <returns>The next change.</returns>
        public DateTimeOffset NextChange(DateTimeOffset now)
        {
            var next = DateTimeOffset.MaxValue;
            for (var day = TradingWindow.DayOf(now); day <= TradingWindow.DayOf(now).AddDays(10); day = day.AddDays(1))
            {
                if (!MarketCalendar.IsMarketDay(day))
                {
                    continue;
                }

                var close = MarketCalendar.CloseTime(day);
                foreach (var schedule in this.Schedules())
                {
                    foreach (var change in new[] { close + schedule.Run, close + schedule.Cutoff })
                    {
                        if (change > now && change < next)
                        {
                            next = change;
                        }
                    }
                }

                if (next != DateTimeOffset.MaxValue)
                {
                    return next;
                }
            }

            return now.AddDays(1);
        }

        private static bool IsOpen(BrokerSchedule schedule, DateTimeOffset now)
        {
            var day = TradingWindow.DayOf(now);
            var close = MarketCalendar.CloseTime(day);
            return MarketCalendar.IsMarketDay(day) && now >= close + schedule.Run && now < close + schedule.Cutoff;
        }

        private IEnumerable<BrokerSchedule> Schedules() => this.schedules.Values.Append(new BrokerSchedule());
    }
}
