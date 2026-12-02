// <copyright file="Joe10State.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text.Json;

    /// <summary>
    /// The Joe 10 at a close: what the forward test's state file (tangent-atlas/TangentAtlas.ForwardTest, <c>state/joe10.json</c>) says.
    /// </summary>
    /// <param name="Close">The close: 4 pm New York time on the state's last date.</param>
    /// <param name="StockShare">The share of the account in stocks after the thermostat (the rest is cash).</param>
    /// <param name="Holdings">The ten holdings.</param>
    public sealed record Joe10State(DateTimeOffset Close, decimal StockShare, IReadOnlyList<Joe10Holding> Holdings)
    {
        /// <summary>
        /// Reads the forward test's state file.  Its <c>units</c> are shares per dollar of the track's value; with the
        /// weights and the share in stocks they give each closing price: price = weight × stock share × value ÷ units.
        /// </summary>
        /// <param name="path">The state file.</param>
        /// <returns>The state.</returns>
        public static Joe10State Read(string path)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            var lastDate = DateOnly.ParseExact(root.GetProperty("last_date").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var value = root.GetProperty("joe10").GetDecimal();
            var portfolio = root.GetProperty("portfolio");

            // stocks_after is the stock holdings' value, in the track's units (1.0 at its start): the share is that over
            // the track's value, which is 1.0 only on the first day.
            var stockShare = portfolio.GetProperty("stocks_after").GetDecimal() / value;
            var units = portfolio.GetProperty("units");
            var holdings = portfolio.GetProperty("weights").EnumerateObject()
                .Select(weight =>
                {
                    var unitsPerDollar = units.GetProperty(weight.Name).GetDecimal();
                    var price = Math.Round(weight.Value.GetDecimal() * stockShare * value / unitsPerDollar, 2, MidpointRounding.AwayFromZero);
                    return new Joe10Holding(weight.Name, weight.Value.GetDecimal(), price);
                })
                .OrderByDescending(holding => holding.Weight)
                .ToArray();
            return new Joe10State(CloseOf(lastDate), stockShare, holdings);
        }

        /// <summary>
        /// The US market's close on a date, 4 pm in New York, as a UTC time.
        /// </summary>
        /// <returns>The close.</returns>
        /// <summary>
        /// A generic Joe 10, for a test account that needs no real data: ten large US companies at equal weights, half the
        /// account in stocks, each at $100 (where the simulated market feed starts a ticker it hasn't priced), at the last
        /// weekday close before a time.  No licensed prices, so the scripts it makes can be shared.
        /// </summary>
        /// <param name="now">The time (default: now).</param>
        /// <returns>The state.</returns>
        public static Joe10State Generic(DateTimeOffset? now = null)
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now ?? DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/New_York")).DateTime);
            while (CloseOf(day) > (now ?? DateTimeOffset.UtcNow) || day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                day = day.AddDays(-1);
            }

            var tickers = new[] { "NVDA", "MSFT", "AAPL", "GOOGL", "AMZN", "META", "AVGO", "TSLA", "BRK.B", "JPM" };
            return new Joe10State(CloseOf(day), 0.5m, tickers.Select(ticker => new Joe10Holding(ticker, 0.1m, 100m)).ToArray());
        }

        public static DateTimeOffset CloseOf(DateOnly date)
        {
            var newYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
            var local = date.ToDateTime(new TimeOnly(16, 0));
            return new DateTimeOffset(local, newYork.GetUtcOffset(local)).ToUniversalTime();
        }
    }
}
