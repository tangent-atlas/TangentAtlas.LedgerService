// <copyright file="AccountSummary.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;

    /// <summary>
    /// An account's totals, for the dashboard: every amount in the account's currency.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Currency">The account's currency.</param>
    /// <param name="MarketValue">Every holding's value, cash included; null while a holding has no value.</param>
    /// <param name="Cash">The value of its cash.</param>
    /// <param name="NetContributions">Deposits less withdrawals.</param>
    /// <param name="Gain">Market value less net contributions.</param>
    /// <param name="ModelId">The model that governs the account: its portfolio's, or a parent portfolio's.</param>
    /// <param name="ModelName">The model's name.</param>
    /// <param name="TargetCash">The share the model's weights leave in cash.</param>
    /// <param name="Allocations">How many allocations its model holds for it now, if it has a model.</param>
    /// <param name="IsWaiting">True when a price is missing or stale, so nothing in the currency is allocated yet.</param>
    public sealed record AccountSummary(Guid AccountId, string Currency, decimal? MarketValue, decimal Cash, decimal NetContributions, decimal? Gain, Guid? ModelId, string? ModelName, decimal? TargetCash, int? Allocations, bool IsWaiting);
}
