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

        /// <summary>
        /// Gets a value indicating whether the day's prices are read from EODHD's delayed feed, every US security in one request a
        /// minute: 100 calls each, 39,100 of the day's 100,000 (founder, December 16).  Only one Brokerage should read it, so it
        /// is off in Development; with it off, each price stays at the last official close.
        /// </summary>
        public bool ReadDelayedPrices { get; init; } = true;

        /// <summary>Gets how often the price engine looks at what the time of day calls for.</summary>
        public TimeSpan TickInterval { get; init; } = TimeSpan.FromSeconds(1);

        /// <summary>Gets when, in the market's time zone, the morning load runs on a trading day.</summary>
        public TimeOnly LoadTime { get; init; } = new(8, 0);

        /// <summary>Gets the exchanges whose securities the Brokerage lists, as EODHD names them.</summary>
        public IReadOnlyList<string> Exchanges { get; init; } = ["NYSE", "NASDAQ", "NYSE ARCA"];

        /// <summary>Gets a value indicating whether exchange-traded funds are listed, as well as common stock.</summary>
        public bool IncludeFunds { get; init; } = true;

        /// <summary>Gets how many calendar days of closes are fetched when there are none: enough to reach the last trading day.</summary>
        public int HistoryDays { get; init; } = 7;
    }
}
