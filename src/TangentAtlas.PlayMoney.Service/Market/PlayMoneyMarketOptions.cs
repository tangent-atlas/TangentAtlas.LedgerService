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

        /// <summary>Gets how often prices move.</summary>
        public TimeSpan TickInterval { get; init; } = TimeSpan.FromSeconds(15);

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

        /// <summary>Gets how many securities go in one live request.</summary>
        public int LiveBatchSize { get; init; } = 20;

        /// <summary>Gets the seed of the made-up prices, for a test; null for a different day each run.</summary>
        public int? Seed { get; init; }
    }
}
