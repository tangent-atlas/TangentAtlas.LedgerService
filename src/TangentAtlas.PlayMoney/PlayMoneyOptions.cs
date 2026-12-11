// <copyright file="PlayMoneyOptions.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney
{
    using System;
    using System.Collections.Generic;

    /// <summary>How the Play Money Brokerage behaves.  Every default is a real broker's behaviour, chosen to be the harder path.</summary>
    public sealed record PlayMoneyOptions
    {
        /// <summary>Gets the time of day the simulated day starts: prices move from here, and market orders fill from here.</summary>
        public TimeOnly SimulatedOpen { get; init; } = new(9, 0);

        /// <summary>Gets the time of day the market closes; every order after it is rejected.</summary>
        public TimeOnly MarketClose { get; init; } = new(16, 0);

        /// <summary>Gets the last time of day a market-on-close order is taken (or cancelled).</summary>
        public TimeOnly MarketOnCloseCutoff { get; init; } = new(15, 50);

        /// <summary>Gets the time zone of the market day (an IANA name).</summary>
        public string MarketTimeZone { get; init; } = "America/New_York";

        /// <summary>Gets the days the market is closed besides weekends.</summary>
        public IReadOnlyList<DateOnly> Holidays { get; init; } = [];

        /// <summary>Gets the currency accounts settle in: the Play Money Dollar.</summary>
        public string SettlementCurrency { get; init; } = "PMD";

        /// <summary>Gets a value indicating whether the Brokerage keeps our order ID.  Off by default, as at Schwab, so the ledger finds orders without it.</summary>
        public bool KeepsClientOrderId { get; init; }

        /// <summary>Gets a value indicating whether orders must be previewed at the Brokerage before they are placed (as at E*Trade and Enfusion).</summary>
        public bool PreviewsAtBroker { get; init; } = true;

        /// <summary>Gets how long a preview stays good for placing.</summary>
        public TimeSpan PreviewLifetime { get; init; } = TimeSpan.FromMinutes(2);

        /// <summary>Gets a value indicating whether a purchase may spend the expected proceeds of sales placed the same day.  On by default; off is the strict setting.</summary>
        public bool SpendSameDayProceeds { get; init; } = true;

        /// <summary>Gets the most items on a page of a list.</summary>
        public int PageSize { get; init; } = 100;

        /// <summary>Gets the most orders in one preview or placement.</summary>
        public int MaximumOrdersPerRequest { get; init; } = 50;

        /// <summary>Gets the most securities in one request for quotes.</summary>
        public int MaximumQuotesPerRequest { get; init; } = 300;

        /// <summary>Gets the longest date range a list may ask for.</summary>
        public int MaximumDateRangeDays { get; init; } = 365;

        /// <summary>Gets how long a request turned away as one too many is told to wait.</summary>
        public TimeSpan RetryAfter { get; init; } = TimeSpan.FromSeconds(30);
    }
}
