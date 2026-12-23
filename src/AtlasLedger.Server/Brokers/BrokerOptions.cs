// <copyright file="BrokerOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Settings for the order router and the brokers it reaches.
    /// </summary>
    public sealed class BrokerOptions
    {
        /// <summary>
        /// The settings section.
        /// </summary>
        public const string SectionName = "Broker";

        /// <summary>
        /// Gets or sets how often the router looks for orders to send and asks the brokers about open ones.
        /// </summary>
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(1);

        /// <summary>
        /// Gets or sets how often each account's records are read from its broker (deposits, transfers, dividends, splits, the
        /// customer's own trades).
        /// </summary>
        public TimeSpan ImportInterval { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>
        /// Gets or sets when, after the close, each account's positions and cash are compared with its broker's, once a market
        /// day: by then the day's fills, dividends and splits are in
        /// (Play Money settles an hour after the close).
        /// </summary>
        public TimeSpan ComparisonTime { get; set; } = TimeSpan.FromMinutes(90);

        /// <summary>
        /// Gets or sets the Play Money Brokerage's address (its own service, <c>broker-design.md</c> §4).  With none, Play
        /// Money accounts' orders wait.
        /// </summary>
        public string? PlayMoneyAddress { get; set; }

        /// <summary>
        /// Gets or sets the key the ledger opens households with at the Play Money Brokerage, as its operator.  A secret: set in
        /// the environment (<c>Broker__PlayMoneyOperatorKey</c>), never in a settings file.
        /// </summary>
        public string? PlayMoneyOperatorKey { get; set; }

        /// <summary>
        /// Gets the run time and cutoff of each broker, by its source's name (Simulator, Schwab); a broker not named uses the
        /// default (<see cref="BrokerSchedule"/>: 15 minutes before the close to the close).  A real broker
        /// runs at 3:40 pm, before the exchanges' 3:50 pm cutoff: <c>"Schwab": { "Run": "-00:20:00", "Cutoff": "-00:10:00" }</c>.
        /// Play Money's prices are fifteen minutes behind, so its run and cutoff are fifteen minutes later: 3:55 and 4:05.  Changing either is a
        /// setting, not code, and the run time is tuned from each run's timings (founder, December 10, 2026).
        /// </summary>
        public Dictionary<string, BrokerSchedule> Schedules { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
