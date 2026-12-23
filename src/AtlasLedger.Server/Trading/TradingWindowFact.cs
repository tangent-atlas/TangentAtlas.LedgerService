// <copyright file="TradingWindowFact.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;

    /// <summary>
    /// Whether orders may go out now: a broker's trading window (from its run to its cutoff, on a market day) and the trading
    /// switch.  The clock is state like any other.
    /// </summary>
    /// <param name="TradingDay">The market day, in New York.</param>
    /// <param name="Now">The time the window last changed, to the minute.</param>
    /// <param name="IsOpen">Whether the window is open and the trading switch is on.</param>
    public sealed record TradingWindowFact(DateOnly TradingDay, DateTimeOffset Now, bool IsOpen)
    {
        /// <summary>
        /// How old a quote may be when the window opens and still size an order: a delayed feed's fifteen minutes, and as long
        /// again for it to have missed some.
        /// </summary>
        public static readonly TimeSpan QuoteAge = TimeSpan.FromMinutes(30);

        /// <summary>Gets the brokers whose own window (from their run to their cutoff) is open; none while the switch is off.</summary>
        public IReadOnlyList<EventSource> OpenBrokers { get; init; } = [];

        /// <summary>
        /// Gets the time a quote must be from, or later, to trade on: any time in the current market day, and while the window
        /// is open, lately (founder, December 16: a feed that stopped at noon must not size the close's orders).
        /// </summary>
        public DateTimeOffset QuotesSince => this.IsOpen ? this.Now - QuoteAge : TradingWindow.StartOf(TradingWindow.MarketDayOf(this.TradingDay));

        /// <summary>Whether another window is the same one: the same day, with the same brokers open.</summary>
        /// <param name="other">The other window.</param>
        /// <returns>True when nothing that reads the window need look again.</returns>
        public bool IsSameAs(TradingWindowFact other)
        {
            ArgumentNullException.ThrowIfNull(other);
            return this.TradingDay == other.TradingDay && this.IsOpen == other.IsOpen && this.OpenBrokers.SequenceEqual(other.OpenBrokers);
        }
    }
}
