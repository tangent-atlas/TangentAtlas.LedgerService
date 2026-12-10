// <copyright file="BrokerOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Settings for the order router and the simulated broker.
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
        /// Gets or sets the fees the simulated broker charges on each fill, as one amount.
        /// </summary>
        public decimal SimulatedFees { get; set; }

        /// <summary>
        /// Gets or sets when the simulated broker fills: at once, at the latest price (for the simulated feed), or at the
        /// next close (for paper accounts on daily closes: an order placed before a market day's close fills at that close,
        /// one placed after it at the next day's, once the close is loaded).
        /// </summary>
        public SimulatedFills SimulatedFills { get; set; } = SimulatedFills.Immediately;

        /// <summary>
        /// Gets or sets a value indicating whether the simulated broker also answers for Schwab, so a demo household's
        /// Schwab account trades before the Schwab connection exists.  Development only: the server refuses to start with it
        /// in any other environment, so a real Schwab account can never be traded against a simulation.
        /// </summary>
        public bool SimulateSchwab { get; set; }

        /// <summary>
        /// Gets the run time and cutoff of each broker, by its source's name (Simulator, Schwab); a broker not named uses the
        /// default (<see cref="BrokerSchedule"/>: 15 minutes before the close to the close).  Play Money runs after the close
        /// on the day's prices: <c>"Simulator": { "Run": "00:45:00", "Cutoff": "04:00:00" }</c>.  Changing either is a setting,
        /// not code (founder, December 9, 2026).
        /// </summary>
        public Dictionary<string, BrokerSchedule> Schedules { get; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
