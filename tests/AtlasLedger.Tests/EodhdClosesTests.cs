// <copyright file="EodhdClosesTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Tests
{
    extern alias server;

    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Options;
    using server::AtlasLedger.Server.Market;
    using Xunit;

    /// <summary>
    /// December 23: SPY's own history at the vendor gave 728.5656 for December 22, and the whole-exchange file the broker settles
    /// at gave the official 728.70, so the statistics valued the account at a close its orders didn't fill at.  The latest
    /// days' closes are the whole-exchange file's.  (Made-up answers of the vendor's shape.)
    /// </summary>
    public sealed class EodhdClosesTests
    {
        private static readonly DateOnly Tuesday = new(2026, 12, 22);

        private static readonly DateTimeOffset Evening = new(2026, 12, 22, 22, 0, 30, TimeSpan.Zero);   // 5:00:30 pm New York

        private static CancellationToken Cancel => TestContext.Current.CancellationToken;

        [Fact]
        public async Task TheLatestDaysClosesAreTheOnesTheBrokerSettlesAt()
        {
            var vendor = new Vendor();
            var source = Source(vendor);
            var closes = await source.GetClosesAsync("SPY", new DateOnly(2026, 12, 1), Tuesday, Cancel);

            Assert.Equal(728.70m, closes.Single(close => close.Date == Tuesday).Close);   // 728.6961 in the file: whole cents, as the broker fills
            Assert.Equal(731.48m, closes.Single(close => close.Date == Tuesday.AddDays(-1)).Close);
            Assert.Equal(700m, closes[0].Close);   // three weeks back: its own history, in whole cents too
            Assert.Equal(closes.Select(close => close.Date).Order(), closes.Select(close => close.Date));

            // One file a day for every ticker, and only of market days; a class letter by the vendor's name.
            var berkshire = await source.GetClosesAsync("BRK.B", Tuesday, Tuesday, Cancel);
            Assert.Equal([new DailyClose(Tuesday, 505.25m)], berkshire);
            Assert.Equal(7, vendor.Files.Count);
            Assert.Equal(7, vendor.Files.Distinct().Count());
        }

        [Fact]
        public async Task ADayWhoseFileIsntOutHasNoCloseYetAndIsAskedForAgain()
        {
            var vendor = new Vendor { IsTodayOut = false };
            var clock = new Clock { Now = Evening };
            var source = new EodhdTreasurySource(new HttpClient(vendor), Options.Create(new MarketHistoryOptions { EodhdApiToken = "made-up" }), clock);
            Assert.Equal(Tuesday.AddDays(-1), (await source.GetClosesAsync("SPY", new DateOnly(2026, 12, 1), Tuesday, Cancel))[^1].Date);

            vendor.IsTodayOut = true;
            clock.Now = Evening.AddMinutes(1);
            Assert.Equal(new DailyClose(Tuesday, 728.70m), (await source.GetClosesAsync("SPY", new DateOnly(2026, 12, 1), Tuesday, Cancel))[^1]);
            Assert.Equal(2, vendor.Files.Count(day => day == Tuesday));
            Assert.Equal(8, vendor.Files.Count);
        }

        private static EodhdTreasurySource Source(Vendor vendor) =>
            new(new HttpClient(vendor), Options.Create(new MarketHistoryOptions { EodhdApiToken = "made-up" }), new Clock { Now = Evening });

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; }

            public override DateTimeOffset GetUtcNow() => this.Now;
        }

        private sealed class Vendor : HttpMessageHandler
        {
            public List<DateOnly> Files { get; } = [];

            public bool IsTodayOut { get; set; } = true;

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var address = request.RequestUri!;
                var query = address.Query.TrimStart('?').Split('&').Select(part => part.Split('=')).ToDictionary(part => part[0], part => part[1]);
                string body;
                if (address.AbsolutePath.EndsWith("/eod-bulk-last-day/US", StringComparison.Ordinal))
                {
                    var day = DateOnly.Parse(query["date"], System.Globalization.CultureInfo.InvariantCulture);
                    this.Files.Add(day);
                    var close = day == Tuesday ? "728.6961" : day == Tuesday.AddDays(-1) ? "731.48" : "700";
                    body = day == Tuesday && !this.IsTodayOut
                        ? "[]"
                        : $"[{{\"code\":\"ODD\",\"date\":\"{day:yyyy-MM-dd}\",\"close\":\"NA\"}},{{\"code\":\"SPY\",\"date\":\"{day:yyyy-MM-dd}\",\"close\":{close}}},{{\"code\":\"BRK-B\",\"date\":\"{day:yyyy-MM-dd}\",\"close\":505.25}}]";
                }
                else
                {
                    var from = DateOnly.Parse(query["from"], System.Globalization.CultureInfo.InvariantCulture);
                    var through = DateOnly.Parse(query["to"], System.Globalization.CultureInfo.InvariantCulture);
                    var rows = Enumerable.Range(0, through.DayNumber - from.DayNumber + 1).Select(from.AddDays)
                        .Where(AtlasLedger.Model.MarketCalendar.IsMarketDay)
                        .Select(day => $"{{\"date\":\"{day:yyyy-MM-dd}\",\"close\":{(day == Tuesday ? "728.5656" : day == Tuesday.AddDays(-1) ? "731.6" : "700.0049")}}}");
                    body = $"[{string.Join(',', rows)}]";
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") });
            }
        }
    }
}
