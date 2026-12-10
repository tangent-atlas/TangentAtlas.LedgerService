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
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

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
            var governing = snapshot.Governances.Where(governance => governance.GoverningPortfolioId is not null).ToDictionary(governance => governance.AccountId, governance => governance.GoverningPortfolioId!.Value);
            var weights = accountIds.ToDictionary(
                accountId => accountId,
                accountId => governing.TryGetValue(accountId, out var portfolioId)
                    ? snapshot.Targets.Where(target => target.PortfolioId == portfolioId).ToDictionary(target => target.AssetId, target => target.Fraction)
                    : new Dictionary<Guid, decimal>());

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
                    var trades = snapshot.Allocations.Count(allocation => allocation.AccountId == accountId && allocation.Currency == currency);
                    var waiting = snapshot.Governances.FirstOrDefault(item => item.AccountId == accountId)?.GoverningPortfolioId is { } portfolioId
                        && snapshot.Breaches.Any(breach => breach.NodeId == portfolioId && breach.Rule == Trading.BreachRules.Named(Trading.BreachRules.CurrencyWaits, currency));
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
                        modelId is null ? null : trades,
                        waiting);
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
