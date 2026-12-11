// <copyright file="ManualClock.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;

    /// <summary>A clock a test sets by hand, in the market's time zone.</summary>
    public sealed class ManualClock : TimeProvider
    {
        private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        private DateTimeOffset now;

        /// <summary>Initializes a new instance of the <see cref="ManualClock"/> class.</summary>
        /// <param name="day">The day, in New York.</param>
        /// <param name="time">The time of day, in New York.</param>
        public ManualClock(DateOnly day, TimeOnly time)
        {
            this.Set(day, time);
        }

        /// <summary>Gets the day it is in New York.</summary>
        public DateOnly Day => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(this.now, NewYork).DateTime);

        /// <inheritdoc/>
        public override DateTimeOffset GetUtcNow() => this.now;

        /// <summary>Sets the clock to a day and time in New York.</summary>
        /// <param name="day">The day.</param>
        /// <param name="time">The time of day.</param>
        public void Set(DateOnly day, TimeOnly time)
        {
            var local = day.ToDateTime(time);
            this.now = new DateTimeOffset(local, NewYork.GetUtcOffset(local)).ToUniversalTime();
        }

        /// <summary>Moves the clock forward.</summary>
        /// <param name="by">How far.</param>
        public void Advance(TimeSpan by) => this.now += by;
    }
}
