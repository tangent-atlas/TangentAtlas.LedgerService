// <copyright file="MarketHoursClock.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using server::AtlasLedger.Server.Jobs;

    /// <summary>
    /// A clock running at the real pace, moved into the middle of a market day (11:00 am New York) unless it is already
    /// between 9:30 am and 2:00 pm on one, so the Play Money Brokerage takes orders whatever time a test runs.
    /// </summary>
    internal sealed class MarketHoursClock : TimeProvider
    {
        private readonly TimeSpan offset;

        /// <summary>
        /// Initializes a new instance of the <see cref="MarketHoursClock"/> class.
        /// </summary>
        public MarketHoursClock()
        {
            var now = DateTimeOffset.UtcNow;
            var local = TimeZoneInfo.ConvertTime(now, MarketCalendar.Zone);
            var day = DateOnly.FromDateTime(local.DateTime);
            var time = TimeOnly.FromDateTime(local.DateTime);
            if (MarketCalendar.IsMarketDay(day) && time >= new TimeOnly(9, 30) && time < new TimeOnly(14, 0))
            {
                return;
            }

            if (time >= new TimeOnly(9, 30))
            {
                day = day.AddDays(1);
            }

            while (!MarketCalendar.IsMarketDay(day))
            {
                day = day.AddDays(1);
            }

            var target = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(11, 0)), MarketCalendar.Zone);
            this.offset = new DateTimeOffset(target, TimeSpan.Zero) - now;
        }

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + this.offset;
    }
}
