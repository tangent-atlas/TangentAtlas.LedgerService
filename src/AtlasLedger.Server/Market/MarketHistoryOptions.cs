// <copyright file="MarketHistoryOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// The market history service's settings.
    /// </summary>
    public sealed class MarketHistoryOptions
    {
        /// <summary>The configuration section.</summary>
        public const string SectionName = "MarketHistory";

        /// <summary>The code of the risk-free rate: the 13-week Treasury bill's coupon equivalent (investment yield).</summary>
        public const string RiskFreeRate = Holdings.AccountHistoryFold.RiskFreeRate;

        /// <summary>Gets or sets the EODHD API token (a secret: user secrets or Key Vault, never in a file).</summary>
        public string? EodhdApiToken { get; set; }

        /// <summary>Gets or sets EODHD's API address.</summary>
        public Uri EodhdAddress { get; set; } = new Uri("https://eodhd.com/api/");

        /// <summary>Gets or sets the Treasury's address (its daily bill rates).</summary>
        public Uri TreasuryAddress { get; set; } = new Uri("https://home.treasury.gov/");

        /// <summary>
        /// Gets or sets the time of day in New York after which a day's closes are expected from the vendor: when the Play Money
        /// broker settles at them.  Earlier, the vendor may answer with the last trade in place of the official close.
        /// </summary>
        public TimeOnly ClosesPublishedAfter { get; set; } = new TimeOnly(17, 0);

        /// <summary>Gets or sets how often the service looks for what's missing (the vendor is asked only for what is).</summary>
        public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromMinutes(1);

        /// <summary>
        /// Gets or sets how many days before a tenant's first event its history starts: enough for the thermostat's 21
        /// daily returns (about 30 calendar days) with room for holidays, so a model under a volatility target can trade
        /// from its first day.
        /// </summary>
        public int DaysBeforeFirstEvent { get; set; } = 45;
    }
}
