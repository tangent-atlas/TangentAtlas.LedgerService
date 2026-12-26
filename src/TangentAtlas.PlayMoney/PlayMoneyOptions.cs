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
        /// <summary>
        /// Gets the time of day prices start to move: the first minute the delayed prices are the day's own.  They are sixteen
        /// minutes behind, so the 9:30 open arrives at 9:46 (measured December 17).
        /// </summary>
        public TimeOnly PricesFrom { get; init; } = new(9, 46);

        /// <summary>Gets the time of day prices stop moving: the last minute they are read, fifteen minutes after the close.</summary>
        public TimeOnly PricesUntil { get; init; } = new(16, 15);

        /// <summary>Gets the time of day the market closes.</summary>
        public TimeOnly MarketClose { get; init; } = new(16, 0);

        /// <summary>
        /// Gets the time of day from which no order is taken (or cancelled).  It is past the close because the prices are fifteen
        /// minutes behind: at 4:05 they are 3:50's, the exchanges' own cutoff (founder, December 16).  The day's official close
        /// is neither read nor shown until the day is settled, so nobody trades on it.
        /// </summary>
        public TimeOnly MarketOnCloseCutoff { get; init; } = new(16, 5);

        /// <summary>
        /// Gets the time of day the day's orders are settled at its official closes.  EODHD publishes a close within minutes,
        /// then revises it for the closing auction's late prints: on December 18 AAPL's read 337.932 at 4:16 and 4:30 and
        /// 337.76 at 5:00 (founder, December 20: settle at 5:00).
        /// </summary>
        public TimeOnly SettleAt { get; init; } = new(17, 0);

        /// <summary>
        /// Gets the time of day, on the next trading day, until which an order waits for its own day's official close when EODHD is
        /// late with it.  On December 24 most of the closes came more than two hours after the settlement began (founder, December
        /// 26: an order isn't lost to a late close at midnight).
        /// </summary>
        public TimeOnly LateCloseUntil { get; init; } = new(8, 0);

        /// <summary>Gets the days the market closes early.  The cutoff, the end of prices and the settlement move as much earlier as the close does.</summary>
        public IReadOnlyList<DateOnly> EarlyCloses { get; init; } = [];

        /// <summary>Gets the time of day the market closes on those days.</summary>
        public TimeOnly EarlyClose { get; init; } = new(13, 0);

        /// <summary>Gets the time zone of the market day (an IANA name).</summary>
        public string MarketTimeZone { get; init; } = "America/New_York";

        /// <summary>Gets the days the market is closed besides weekends.</summary>
        public IReadOnlyList<DateOnly> Holidays { get; init; } = [];

        /// <summary>Gets the currency accounts settle in: the Play Money Dollar.</summary>
        public string SettlementCurrency { get; init; } = "PMD";

        /// <summary>Gets a value indicating whether the Brokerage keeps our order ID.  Off by default, as at Schwab, so the ledger finds orders without it.</summary>
        public bool KeepsClientOrderId { get; init; }

        /// <summary>
        /// Gets a value indicating whether market orders are taken too, and filled at once at the last price, as a real broker
        /// does.  Off by default: the day's prices are delayed, and nothing fills at them (founder, December 16).
        /// </summary>
        public bool TakesMarketOrders { get; init; }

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
