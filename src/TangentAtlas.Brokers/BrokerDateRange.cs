// <copyright file="BrokerDateRange.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>A range of days, both ends included, in the broker's market's time zone.</summary>
    /// <param name="From">The first day.</param>
    /// <param name="To">The last day.</param>
    public sealed record BrokerDateRange(DateOnly From, DateOnly To)
    {
        /// <summary>Gets the number of days in the range.</summary>
        public int Days => this.To.DayNumber - this.From.DayNumber + 1;

        /// <summary>Makes a range of one day.</summary>
        /// <param name="day">The day.</param>
        /// <returns>The range.</returns>
        public static BrokerDateRange Of(DateOnly day) => new(day, day);

        /// <summary>Says whether a day is in the range.</summary>
        /// <param name="day">The day.</param>
        /// <returns>True if it is.</returns>
        public bool Contains(DateOnly day) => day >= this.From && day <= this.To;
    }
}
