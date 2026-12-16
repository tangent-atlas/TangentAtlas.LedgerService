// <copyright file="MarketHistoryWakeTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias client;
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using client::AtlasLedger.Client.Api;
    using client::AtlasLedger.Client.Scripts;
    using client::AtlasLedger.Client.TestData;
    using client::AtlasLedger.Model;
    using Microsoft.Extensions.DependencyInjection;
    using server::AtlasLedger.Server.Market;
    using Xunit;

    /// <summary>
    /// December 14: after Commit Changes the holdings took up to a minute to appear.  The rules had added the index's
    /// companies at once, but their closes waited for the market history's next pass, a minute apart.  A write to a tenant
    /// now runs a pass at once.
    /// </summary>
    public sealed class MarketHistoryWakeTests
    {
        [Fact]
        public async Task ACompanyAddedToAHouseholdGetsItsClosesWithoutWaitingForTheNextPass()
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            await using var server = ServerFixture.With(
                ["--Services:StartOn=rules", "--MarketHistory:RefreshInterval=01:00:00"],
                services => services.AddSingleton<IMarketHistorySource>(new Vendor()));
            await server.InitializeAsync();
            var tool = new LedgerApiClient(server.HttpClient, DevelopmentCallers.Tool);
            var tenantId = Guid.NewGuid();
            await tool.ApplyAsync(tenantId, Joe10Account.Reference(OrderRoutingTests.ReadState()), cancellationToken);
            var partition = server.Services.GetRequiredService<server::AtlasLedger.Model.Ledger>().GetPartition(tenantId);
            var lastClose = MarketCalendar.PreviousMarketDay(DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, MarketCalendar.Zone).DateTime));

            // The first pass: the household's own tickers.  The next timed pass is an hour away.
            await tool.SetServiceAsync("market-history", isOn: true, cancellationToken: cancellationToken);
            await ClosedAsync(partition, "BBB", lastClose, cancellationToken);
            Assert.Null(partition.FindClosingPrice(SymbolScheme.Ticker, "NEWCO", CurrencyCode.UnitedStatesDollar, lastClose));

            // A company the household didn't know (as the rules add an index's members): its closes come in seconds.
            var assetId = Guid.NewGuid();
            await tool.ApplyAsync(
                tenantId,
                new LedgerScript()
                    .Insert("Node", new NodeDto { NodeId = assetId, DisplayName = "NEWCO", FullName = "New Company Inc", NodeStatus = NodeStatus.Active, NodeType = NodeType.Asset })
                    .Insert("Asset", new AssetDto { AssetId = assetId, AssetType = AssetType.Equity, QuoteCurrency = CurrencyCode.UnitedStatesDollar, QuantityFactor = ValueFactor.One, PriceFactor = ValueFactor.One })
                    .Insert("Equity", new EquityDto { AssetId = assetId, EquityType = EquityType.CommonStock })
                    .Insert("Symbol", new SymbolDto { Scheme = SymbolScheme.Ticker, Code = "NEWCO", Currency = CurrencyCode.UnitedStatesDollar, NodeId = assetId }),
                cancellationToken);
            await ClosedAsync(partition, "NEWCO", lastClose, cancellationToken);
        }

        private static async Task ClosedAsync(server::AtlasLedger.Model.Primary.LedgerPartition partition, string ticker, DateOnly day, CancellationToken cancellationToken)
        {
            var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
            while (partition.FindClosingPrice(SymbolScheme.Ticker, ticker, CurrencyCode.UnitedStatesDollar, day) is null)
            {
                Assert.True(DateTimeOffset.UtcNow < deadline, $"The history never loaded {ticker}'s closes.");
                await Task.Delay(100, cancellationToken);
            }
        }

        /// <summary>A vendor with every weekday's close, and no dividends or splits.</summary>
        private sealed class Vendor : IMarketHistorySource
        {
            public Task<IReadOnlyList<DailyClose>> GetClosesAsync(string ticker, DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<DailyClose>>(Enumerable.Range(0, through.DayNumber - from.DayNumber + 1)
                    .Select(from.AddDays)
                    .Where(MarketCalendar.IsMarketDay)
                    .Select(day => new DailyClose(day, 50m + (day.DayNumber % 10)))
                    .ToArray());

            public Task<IReadOnlyList<CashDividend>> GetDividendsAsync(string ticker, DateOnly from, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<CashDividend>>([]);

            public Task<IReadOnlyList<StockSplit>> GetSplitsAsync(string ticker, DateOnly from, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<StockSplit>>([]);

            public Task<IReadOnlyList<DailyRate>> GetRatesAsync(string code, DateOnly from, CancellationToken cancellationToken) =>
                Task.FromResult<IReadOnlyList<DailyRate>>([new DailyRate(from, 0.04m)]);
        }
    }
}
