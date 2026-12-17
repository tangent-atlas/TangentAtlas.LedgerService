// <copyright file="RebalanceDayTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Server.Brokers;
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
            Assert.Equal(due, TradingWindow.IsRebalanceDue(Monday, Closed(Monday, hour, minute)));
        }

        [Fact]
        public void ARebalanceDayStaysDueWhileABrokerWithDelayedPricesIsStillTrading()
        {
            // Founder, December 16: Play Money trades until 4:05, at prices fifteen minutes behind.
            Assert.True(TradingWindow.IsRebalanceDue(Monday, new TradingWindowFact(Monday, At(Monday, 16, 3), IsOpen: true)));
            Assert.False(TradingWindow.IsRebalanceDue(Monday, Closed(Monday, 16, 5)));
        }

        [Fact]
        public void AnEarlyCloseMovesTheTradingWindowWithIt()
        {
            var christmasEve = new DateOnly(2026, 12, 24);
            var options = new BrokerOptions();
            options.Schedules["Simulator"] = new BrokerSchedule { Run = TimeSpan.FromMinutes(-5), Cutoff = TimeSpan.FromMinutes(5) };
            var schedule = new TradingSchedule(Options.Create(options));

            Assert.Equal(At(christmasEve, 13, 0), MarketCalendar.CloseTime(christmasEve));
            Assert.Equal(TradingSchedule.Phase.Closed, schedule.PhaseOf(EventSource.Simulator, At(christmasEve, 12, 54)).Phase);
            Assert.Equal(TradingSchedule.Phase.Open, schedule.PhaseOf(EventSource.Simulator, At(christmasEve, 13, 4)).Phase);
            Assert.Equal(TradingSchedule.Phase.PastCutoff, schedule.PhaseOf(EventSource.Simulator, At(christmasEve, 13, 5)).Phase);
        }

        [Fact]
        public void NoOtherDayIsARebalanceDay()
        {
            Assert.False(TradingWindow.IsRebalanceDue(null, Closed(Monday, 15, 45)));
            Assert.False(TradingWindow.IsRebalanceDue(Monday.AddDays(1), Closed(Monday, 15, 45)));
            Assert.False(TradingWindow.IsRebalanceDue(Monday, Closed(Monday.AddDays(1), 15, 45)));
        }

        private static TradingWindowFact Closed(DateOnly day, int hour, int minute) => new(day, At(day, hour, minute), IsOpen: false);

        private static DateTimeOffset At(DateOnly day, int hour, int minute)
        {
            var local = day.ToDateTime(new TimeOnly(hour, minute));
            return new DateTimeOffset(local, MarketCalendar.Zone.GetUtcOffset(local));
        }
    }
}
