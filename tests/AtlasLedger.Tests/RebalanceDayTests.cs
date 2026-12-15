// <copyright file="RebalanceDayTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using AtlasLedger.Model;
    using server::AtlasLedger.Server.Trading;
    using Xunit;

    /// <summary>
    /// December 14: a rebalance day trades every holding to its weight, without the band, only until its close.  After the
    /// close its run is over; measured without the band at the evening's prices, holdings whose whole-share target had moved
    /// by a share showed out of sync until midnight, though the next run, at the band, would trade none of them.
    /// </summary>
    public sealed class RebalanceDayTests
    {
        private static readonly DateOnly Monday = new(2026, 12, 14);

        [Theory]
        [InlineData(0, 0, true)] // midnight
        [InlineData(15, 45, true)] // the run
        [InlineData(15, 59, true)]
        [InlineData(16, 0, false)] // the close
        [InlineData(16, 20, false)] // the evening's prices
        [InlineData(23, 59, false)]
        public void ARebalanceDayIsDueUntilItsClose(int hour, int minute, bool due)
        {
            Assert.Equal(due, TradingWindow.IsRebalanceDue(Monday, At(Monday, hour, minute)));
        }

        [Fact]
        public void NoOtherDayIsARebalanceDay()
        {
            Assert.False(TradingWindow.IsRebalanceDue(null, At(Monday, 15, 45)));
            Assert.False(TradingWindow.IsRebalanceDue(Monday.AddDays(1), At(Monday, 15, 45)));
            Assert.False(TradingWindow.IsRebalanceDue(Monday, At(Monday.AddDays(1), 15, 45)));
        }

        private static DateTimeOffset At(DateOnly day, int hour, int minute)
        {
            var local = day.ToDateTime(new TimeOnly(hour, minute));
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
        }
    }
}
