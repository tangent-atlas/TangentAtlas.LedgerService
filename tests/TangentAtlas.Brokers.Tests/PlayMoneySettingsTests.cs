// <copyright file="PlayMoneySettingsTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Linq;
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
            Assert.Contains(new DateOnly(2026, 12, 24), options.EarlyCloses);
            Assert.Equal((new TimeOnly(9, 46), new TimeOnly(16, 5), new TimeOnly(16, 15), new TimeOnly(17, 0)), (options.PricesFrom, options.MarketOnCloseCutoff, options.PricesUntil, options.SettleAt));
            Assert.True(market.ReadDelayedPrices);
        }

        [Fact]
        public void ADevelopmentBrokerageDoesNotSpendTheDaysCalls()
        {
            var app = PlayMoneyServer.Build(["--environment", "Development", "--PlayMoney:Market:Enabled=false"]);

            Assert.False(app.Services.GetRequiredService<PlayMoneyMarketOptions>().ReadDelayedPrices);
        }

        [Fact]
        public void TheBrokerageAndTheLedgerKeepTheSameMarketDays()
        {
            var options = PlayMoneyServer.Build(["--PlayMoney:Market:Enabled=false"]).Services.GetRequiredService<PlayMoneyOptions>();

            Assert.Equal(AtlasLedger.Model.MarketCalendar.Holidays.Order(), options.Holidays.Order());
            Assert.Equal(AtlasLedger.Model.MarketCalendar.EarlyCloses.Order(), options.EarlyCloses.Order());
        }
    }
}
