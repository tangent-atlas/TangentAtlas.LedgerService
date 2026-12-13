// <copyright file="MarketFeedOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// Settings for the market data feed: the brokers' quotes (<see cref="BrokerQuoteFeed"/>).  Whether it runs is not a
    /// setting: it runs while its switch is on.
    /// </summary>
    public sealed class MarketFeedOptions
    {
        /// <summary>
        /// The settings section.
        /// </summary>
        public const string SectionName = "MarketFeed";

        /// <summary>
        /// Gets or sets how often the brokers are asked for quotes: four times a second, as a broker's quote screen updates
        /// (founder, December 11: real-time prices move smoothly, sub-second).  One request a broker covers every household.
        /// </summary>
        public TimeSpan TickInterval { get; set; } = TimeSpan.FromMilliseconds(250);
    }
}
