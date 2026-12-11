// <copyright file="WireLimits.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System.Collections.Generic;

    /// <summary>GET /v1/limits.</summary>
    /// <param name="OrderTypes">Order types taken.</param>
    /// <param name="Durations">Durations taken.</param>
    /// <param name="MaximumOrdersPerRequest">Most orders a preview or placement.</param>
    /// <param name="MaximumQuotesPerRequest">Most securities a request for quotes.</param>
    /// <param name="MaximumDateRangeDays">Longest date range of a list.</param>
    /// <param name="RequestsPerMinute">Requests allowed a minute, if limited.</param>
    /// <param name="RateLimitScope">"perCustomer", "perApplication" or "unknown".</param>
    /// <param name="MarketTimeZone">The market day's time zone.</param>
    /// <param name="MarketOnCloseCutoff">The market-on-close cutoff, HH:mm.</param>
    /// <param name="MarketClose">The close, HH:mm.</param>
    /// <param name="KeepsClientOrderId">Whether orders keep the client's ID.</param>
    /// <param name="PreviewsAtBroker">Whether orders are previewed here before placing.</param>
    /// <param name="TransactionRevisionDays">Days a transaction may still change.</param>
    /// <param name="SettlementCurrency">The accounts' currency.</param>
    public sealed record WireLimits(
        IReadOnlyList<string> OrderTypes,
        IReadOnlyList<string> Durations,
        int MaximumOrdersPerRequest,
        int MaximumQuotesPerRequest,
        int MaximumDateRangeDays,
        int? RequestsPerMinute,
        string RateLimitScope,
        string MarketTimeZone,
        string MarketOnCloseCutoff,
        string MarketClose,
        bool KeepsClientOrderId,
        bool PreviewsAtBroker,
        int TransactionRevisionDays,
        string SettlementCurrency);
}
