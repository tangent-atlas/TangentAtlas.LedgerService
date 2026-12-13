// <copyright file="PlayMoneySettingsTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using Microsoft.Extensions.DependencyInjection;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Service;
    using TangentAtlas.PlayMoney.Service.Market;
    using Xunit;

    /// <summary>The Brokerage's settings file is read as written.</summary>
    public sealed class PlayMoneySettingsTests
    {
        [Fact]
        public void TheSettingsFileGivesTheDayAndTheHolidays()
        {
            var app = PlayMoneyServer.Build(["--PlayMoney:Market:Enabled=false"]);
            var options = app.Services.GetRequiredService<PlayMoneyOptions>();
            var market = app.Services.GetRequiredService<PlayMoneyMarketOptions>();

            Assert.Contains(new DateOnly(2026, 12, 25), options.Holidays);
            Assert.Equal(new TimeOnly(15, 50), options.MarketOnCloseCutoff);
            Assert.Equal(PlayMoneyPriceMode.Simulated, market.Mode);
            Assert.Equal(TimeSpan.FromMilliseconds(100), market.TickInterval);
            Assert.Equal((10_000.0, 4.0, 20), (market.AverageTradeValue, market.MaximumTradesPerSecond, market.VolumeDays));
        }
    }
}
