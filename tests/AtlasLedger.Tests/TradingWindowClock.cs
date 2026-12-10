// <copyright file="TradingWindowClock.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using server::AtlasLedger.Server.Jobs;
    using server::AtlasLedger.Server.Trading;

    /// <summary>
    /// A clock running at the real pace, moved to just inside a trading window (3:45 pm New York on a market day) with at
    /// least ten minutes of it left, so a test sees the rules send their orders whatever time it runs.
    /// </summary>
    internal sealed class TradingWindowClock : TimeProvider
    {
        private readonly TimeSpan offset;

        public TradingWindowClock()
        {
            var now = DateTimeOffset.UtcNow;
            var target = now;
            if (!TradingWindow.IsOpen(target) || MarketCalendar.CloseTime(TradingWindow.DayOf(target)) - target < TimeSpan.FromMinutes(10))
            {
                target = TradingWindow.NextChange(target);
                if (!TradingWindow.IsOpen(target))
                {
                    target = TradingWindow.NextChange(target);
                }

                target += TimeSpan.FromSeconds(30);
            }

            this.offset = target - now;
        }

        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + this.offset;
    }
}
