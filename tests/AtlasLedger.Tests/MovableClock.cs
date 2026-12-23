// <copyright file="MovableClock.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    using System;
    using System.Threading;
    using AtlasLedger.Model;

    /// <summary>
    /// A clock running at the real pace from a time in New York on the next market day with a full session, which a test moves
    /// to another time that day: from the morning to the run.
    /// </summary>
    internal sealed class MovableClock : TimeProvider
    {
        private readonly DateOnly day;

        private long offset;

        /// <summary>
        /// Initializes a new instance of the <see cref="MovableClock"/> class.
        /// </summary>
        /// <param name="time">The time it starts at.</param>
        public MovableClock(TimeOnly time)
        {
            this.day = DateOnly.FromDateTime(DateTime.UtcNow);
            do
            {
                this.day = this.day.AddDays(1);
            }
            while (!MarketCalendar.IsMarketDay(this.day) || MarketCalendar.EarlyCloses.Contains(this.day));
            this.MoveTo(time);
        }

        /// <summary>Moves to a time that day.</summary>
        /// <param name="time">The time, in New York.</param>
        public void MoveTo(TimeOnly time)
        {
            var local = this.day.ToDateTime(time);
            Interlocked.Exchange(ref this.offset, (new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local)) - DateTimeOffset.UtcNow).Ticks);
        }

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + TimeSpan.FromTicks(Interlocked.Read(ref this.offset));
    }
}
