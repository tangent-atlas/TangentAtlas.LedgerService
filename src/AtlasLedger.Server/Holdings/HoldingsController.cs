// <copyright file="HoldingsController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Orders;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// A holding as the API returns it, valued at its effective price.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="AssetType">The asset's type.</param>
    /// <param name="Quantity">The quantity held.</param>
    /// <param name="CostBasis">The cost of what is held; null when unknown.</param>
    /// <param name="IsOverridden">True when an override in force set the quantity.</param>
    /// <param name="Price">The effective price, as quoted, if the asset has one.</param>
    /// <param name="QuoteCurrency">The currency the price is in.</param>
    /// <param name="PriceSource">Where the price came from.</param>
    /// <param name="Currency">The currency its cost basis and market value are in: its own (an account has no currency, and
    /// nothing here is converted).</param>
    /// <param name="MarketValue">Quantity × QuantityFactor × price × PriceFactor, if there is a price.</param>
    /// <param name="Weight">Its share of what the account holds in its currency, if every such holding has a value.</param>
    /// <param name="TargetWeight">Its weight in the governing model (a fraction of its currency's pool across the portfolio),
    /// if the account has a model (none for cash, which is what the weights leave over).</param>
    public sealed record HoldingDto(
        Guid AccountId,
        Guid AssetId,
        AssetType AssetType,
        decimal Quantity,
        decimal? CostBasis,
        bool IsOverridden,
        decimal? Price,
        string QuoteCurrency,
        PriceSource? PriceSource,
        string Currency,
        decimal? MarketValue,
        decimal? Weight,
        decimal? TargetWeight);

    /// <summary>
    /// An account's totals, for the dashboard.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Currency">The currency of this summary: an account has a summary for each currency it holds or has been
    /// paid in (none, empty, for an account with nothing), and every amount is in it.</param>
    /// <param name="MarketValue">Every holding's value, cash included; null while a holding has no value.</param>
    /// <param name="Cash">The value of its cash.</param>
    /// <param name="NetContributions">Deposits less withdrawals.</param>
    /// <param name="Gain">Market value less net contributions.</param>
    /// <param name="ModelId">The model that governs the account (its portfolio's, or a parent portfolio's); null when none
    /// does.</param>
    /// <param name="ModelName">The model's name.</param>
    /// <param name="TargetCash">The share a fixed-weights model's weights in this currency leave in cash; null for any other
    /// model, a currency the model names nothing in, or none.</param>
    /// <param name="ProposedTrades">How many trades its model calls for now, if it has a model.</param>
    /// <param name="IsWaiting">True when a price is missing or stale, so no trade can be proposed yet.</param>
    public sealed record AccountSummaryDto(
        Guid AccountId,
        string Currency,
        decimal? MarketValue,
        decimal Cash,
        decimal NetContributions,
        decimal? Gain,
        Guid? ModelId,
        string? ModelName,
        decimal? TargetCash,
        int? ProposedTrades,
        bool IsWaiting);

    /// <summary>
    /// A tenant's holdings and prices at the end of the last rules cycle.
    /// </summary>
    /// <param name="AsOf">When the rules last ran.</param>
    /// <param name="Holdings">The holdings with any quantity (zero holdings are left out), each valued in its account's
    /// currency.</param>
    /// <param name="Prices">Each priced asset's effective price.</param>
    /// <param name="Rates">Each published rate between currencies.</param>
    /// <param name="Accounts">Each account's totals.</param>
    /// <param name="Problems">Events left out of these holdings, and why.</param>
    public sealed record HoldingsDto(DateTimeOffset AsOf, IReadOnlyList<HoldingDto> Holdings, IReadOnlyList<EffectivePrice> Prices, IReadOnlyList<CurrencyRate> Rates, IReadOnlyList<AccountSummaryDto> Accounts, IReadOnlyList<EventProblem> Problems);

    /// <summary>
    /// Serves what the tenant's transactions add up to: the rules' published snapshot, never the ledger's tables.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/holdings")]
    public sealed class HoldingsController : ControllerBase
    {
        private readonly HoldingsStore store;

        /// <summary>
        /// Initializes a new instance of the <see cref="HoldingsController"/> class.
        /// </summary>
        /// <param name="store">The rules' snapshots.</param>
        public HoldingsController(HoldingsStore store)
        {
            this.store = store;
        }

        /// <summary>
        /// Gets the tenant's holdings.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <returns>The holdings, or 409 when the rules engine hasn't run for the tenant (it is switched off, or just starting).</returns>
        [HttpGet]
        [Authorize(Policy = LedgerAccessPolicies.EventRead)]
        public ActionResult<HoldingsDto> Get(Guid tenantId)
        {
            if (this.store.Find(tenantId) is not { } snapshot)
            {
                return this.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    title: "No holdings yet.",
                    detail: "The rules engine hasn't run for this tenant since it was switched on. Switch it on (services on rules) and try again.");
            }

            var prices = snapshot.Prices.ToDictionary(price => price.AssetId);
            var rates = snapshot.Rates.ToDictionary(rate => (rate.FromCurrency, rate.ToCurrency), rate => rate.Rate);
            var held = snapshot.Positions.Where(position => position.Quantity != 0m).ToArray();

            // An account has no currency: each holding is valued in its own currency, and an account's figures are summed in
            // each currency it holds, never converted.
            var values = held.ToDictionary(position => (position.AccountId, position.AssetId), position => HoldingFold.MarketValue(position, prices.GetValueOrDefault(position.AssetId), rates, position.QuoteCurrency));
            var accountIds = held.Select(position => position.AccountId)
                .Concat(snapshot.Flows.Select(flow => flow.AccountId))
                .Concat(snapshot.Accounts.Select(account => account.AccountId))
                .Distinct()
                .OrderBy(accountId => accountId)
                .ToArray();
            var books = accountIds
                .SelectMany(accountId =>
                {
                    var currencies = held.Where(position => position.AccountId == accountId).Select(position => position.QuoteCurrency)
                        .Concat(snapshot.Flows.Where(flow => flow.AccountId == accountId).Select(flow => flow.Currency))
                        .Distinct(StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                        .ToArray();
                    return currencies.Length == 0 ? [(accountId, Currency: string.Empty)] : currencies.Select(currency => (accountId, Currency: currency));
                })
                .ToArray();
            var totals = books.ToDictionary(
                book => book,
                book =>
                {
                    var bookValues = held.Where(position => position.AccountId == book.accountId && position.QuoteCurrency == book.Currency).Select(position => values[(position.AccountId, position.AssetId)]).ToArray();
                    return bookValues.Any(value => value is null) ? (decimal?)null : bookValues.Sum(value => value!.Value);
                });
            var accountFacts = snapshot.Accounts.ToDictionary(account => account.AccountId);
            var governed = snapshot.Governances.Where(governance => governance.ModelId is not null).ToDictionary(governance => governance.AccountId, governance => governance.ModelId!.Value);
            var models = snapshot.Models.ToDictionary(model => model.ModelId);
            var weights = accountIds.ToDictionary(
                accountId => accountId,
                accountId => governed.TryGetValue(accountId, out var modelId) ? Rebalancing.WeightsOf(snapshot.Weights, modelId) : new Dictionary<Guid, decimal>());

            var holdings = held
                .OrderBy(position => position.AccountId)
                .ThenBy(position => position.AssetType)
                .ThenBy(position => position.AssetId)
                .Select(position =>
                {
                    var price = prices.GetValueOrDefault(position.AssetId);
                    var value = values[(position.AccountId, position.AssetId)];
                    var total = totals[(position.AccountId, position.QuoteCurrency)];
                    var targets = weights[position.AccountId];
                    return new HoldingDto(
                        position.AccountId,
                        position.AssetId,
                        position.AssetType,
                        position.Quantity,
                        position.CostBasis,
                        position.IsOverridden,
                        price?.Price,
                        position.QuoteCurrency,
                        price?.Source,
                        position.QuoteCurrency,
                        value,
                        value is { } worth && total is > 0m ? worth / total.Value : null,
                        !governed.ContainsKey(position.AccountId) || position.AssetType == AssetType.Cash ? null : targets.GetValueOrDefault(position.AssetId));
                })
                .ToArray();

            var assets = snapshot.Positions.GroupBy(position => position.AssetId).ToDictionary(group => group.Key, group => group.First().QuoteCurrency);
            var accounts = books
                .Select(book =>
                {
                    var (accountId, currency) = book;
                    var positions = held.Where(position => position.AccountId == accountId && position.QuoteCurrency == currency).ToArray();
                    var cash = positions.Where(position => position.AssetType == AssetType.Cash).Sum(position => values[(position.AccountId, position.AssetId)] ?? 0m);
                    var contributions = snapshot.Flows.FirstOrDefault(flow => flow.AccountId == accountId && flow.Currency == currency)?.NetContributions ?? 0m;
                    var total = totals[book];
                    Guid? modelId = governed.TryGetValue(accountId, out var governing) ? governing : null;
                    var named = weights[accountId].Where(pair => assets.GetValueOrDefault(pair.Key) == currency).ToArray();
                    var proposal = snapshot.Proposals.FirstOrDefault(item => item.AccountId == accountId);
                    return new AccountSummaryDto(
                        accountId,
                        currency,
                        total,
                        cash,
                        contributions,
                        total - contributions,
                        modelId,
                        modelId is { } id && models.TryGetValue(id, out var model) ? model.Name : null,
                        modelId is { } fixedId && models.TryGetValue(fixedId, out var kind) && kind.ModelKind == ModelKind.FixedWeights && named.Length > 0 ? 1m - named.Sum(pair => pair.Value) : null,
                        proposal?.Trades.Count,
                        proposal?.IsWaiting ?? false);
                })
                .ToArray();

            return this.Ok(new HoldingsDto(
                snapshot.AsOf,
                holdings,
                snapshot.Prices.OrderBy(price => price.AssetId).ToArray(),
                snapshot.Rates.OrderBy(rate => rate.FromCurrency, StringComparer.Ordinal).ThenBy(rate => rate.ToCurrency, StringComparer.Ordinal).ToArray(),
                accounts,
                snapshot.Problems.OrderBy(problem => problem.EventId).ToArray()));
        }
    }
}
