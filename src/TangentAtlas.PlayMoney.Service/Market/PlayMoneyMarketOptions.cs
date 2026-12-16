// <copyright file="PlayMoneyMarketOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;

    /// <summary>How the Brokerage gets its prices.  The EODHD token is never here: it is read from EODHD_API_TOKEN.</summary>
    public sealed record PlayMoneyMarketOptions
    {
        /// <summary>The environment variable holding the EODHD token.</summary>
        public const string TokenVariable = "EODHD_API_TOKEN";

        /// <summary>Gets a value indicating whether prices move and the day is settled (a test drives the books itself).</summary>
        public bool Enabled { get; init; } = true;

        /// <summary>Gets where the day's prices come from.</summary>
        public PlayMoneyPriceMode Mode { get; init; } = PlayMoneyPriceMode.Simulated;

        /// <summary>
        /// Gets how often the price engine looks for trades that have come (each security trades at its own random moments;
        /// this is only how finely they are timed).
        /// </summary>
        public TimeSpan TickInterval { get; init; } = TimeSpan.FromMilliseconds(100);

        /// <summary>Gets the value of an average trade on the exchanges, in dollars: a day's trades are its dollar volume over this.</summary>
        public double AverageTradeValue { get; init; } = 10_000;

        /// <summary>
        /// Gets the most a security's price updates a second, as a broker's quote screen shows it (a busy stock trades far
        /// more often; the screen shows a few updates a second).
        /// </summary>
        public double MaximumTradesPerSecond { get; init; } = 4;

        /// <summary>Gets how often a security trades when its volume isn't known.</summary>
        public double DefaultTradesPerSecond { get; init; } = 0.5;

        /// <summary>Gets how many trading days of volume a security's average daily dollar volume is taken over.</summary>
        public int VolumeDays { get; init; } = 20;

        /// <summary>Gets when, in the market's time zone, the morning load runs on a trading day.</summary>
        public TimeOnly LoadTime { get; init; } = new(8, 0);

        /// <summary>Gets the exchanges whose securities the Brokerage lists, as EODHD names them.</summary>
        public IReadOnlyList<string> Exchanges { get; init; } = ["NYSE", "NASDAQ"];

        /// <summary>Gets a value indicating whether exchange-traded funds are listed, as well as common stock.</summary>
        public bool IncludeFunds { get; init; } = true;

        /// <summary>Gets how many calendar days of closes are fetched when there are none (for each security's volatility).</summary>
        public int HistoryDays { get; init; } = 365;

        /// <summary>Gets the daily volatility used for a security with fewer than 20 closes.</summary>
        public double DefaultDailyVolatility { get; init; } = 0.015;

        /// <summary>Gets how recently a quote must have been asked for, for live mode to keep fetching it.</summary>
        public TimeSpan WatchWindow { get; init; } = TimeSpan.FromMinutes(10);

        /// <summary>
        /// Gets when, in the market's time zone, live mode starts asking EODHD for prices on a trading day.  Each security asked
        /// for costs a call of the day's allowance, so by default prices are asked for only over the order window before the
        /// market-on-close cutoff (founder, December 16: the ledger sizes its orders at 3:40 from these prices).  Before this the
        /// last close stands.
        /// </summary>
        public TimeOnly LiveFrom { get; init; } = new(15, 30);

        /// <summary>Gets how often live mode asks EODHD for the watched securities' prices (EODHD's delayed prices move once a minute).</summary>
        public TimeSpan LiveInterval { get; init; } = TimeSpan.FromMinutes(1);

        /// <summary>Gets how many securities go in one live request.</summary>
        public int LiveBatchSize { get; init; } = 20;

        /// <summary>Gets the seed of the made-up prices, for a test; null for a different day each run.</summary>
        public int? Seed { get; init; }
    }
}
