// <copyright file="ProposeRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// What each portfolio's model calls for now, kept current as prices, holdings, weights and orders change: a live
    /// network, not a job.  The 3:45 sweep turns it into orders.
    /// </summary>
    [Name("Orders.Propose")]
    [Priority(-100)]
    public sealed class ProposeRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            ModelPool pool = default!;
            ModelFact model = default!;
            ClockFact clock = default!;
            IEnumerable<WeightFact> weights = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<EffectivePrice> prices = default!;
            IEnumerable<OrderState> orders = default!;
            IEnumerable<CashShareSet> shares = default!;
            IEnumerable<SymbolFact> tickers = default!;
            IEnumerable<SymbolFact> symbols = default!;
            IEnumerable<IndexModelFact> indexes = default!;
            IEnumerable<AccountFact> accounts = default!;
            IEnumerable<InstitutionFact> institutions = default!;
            IEnumerable<ListingFact> listings = default!;
            IEnumerable<PortfolioFact> portfolios = default!;

            this.When()
                .Match(() => pool)
                .Match(() => model, candidate => candidate.ModelId == pool.ModelId, candidate => PortfolioRules.Trades(candidate))
                .Match(() => clock)
                .Query(() => weights, query => query.Match<WeightFact>(item => item.ModelId == model.ModelId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(item => pool.Members.Contains(item.AccountId)).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>().Collect())
                .Query(() => orders, query => query.Match<OrderState>().Collect())
                .Query(() => shares, query => query.Match<CashShareSet>(item => item.PortfolioId == pool.PortfolioId).Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(item => item.Scheme == SymbolScheme.Ticker).Collect())
                .Query(() => symbols, query => query.Match<SymbolFact>().Collect())
                .Query(() => indexes, query => query.Match<IndexModelFact>(item => item.ModelId == model.ModelId).Collect())
                .Query(() => accounts, query => query.Match<AccountFact>(item => pool.Tradable.Contains(item.AccountId)).Collect())
                .Query(() => institutions, query => query.Match<InstitutionFact>().Collect())
                .Query(() => listings, query => query.Match<ListingFact>().Collect())
                .Query(() => portfolios, query => query.Match<PortfolioFact>(item => item.PortfolioId == pool.PortfolioId).Collect());
            this.Then()
                .Yield(_ => Propose(pool, model, clock, weights, positions, assets, prices, orders, shares, tickers, symbols, indexes.FirstOrDefault(), accounts, institutions, listings, portfolios));
        }

        private static PoolPlan Propose(
            ModelPool pool,
            ModelFact model,
            ClockFact clock,
            IEnumerable<WeightFact> weights,
            IEnumerable<PositionState> positions,
            IEnumerable<AssetFact> assets,
            IEnumerable<EffectivePrice> prices,
            IEnumerable<OrderState> orders,
            IEnumerable<CashShareSet> shares,
            IEnumerable<SymbolFact> tickers,
            IEnumerable<SymbolFact> symbols,
            IndexModelFact? index,
            IEnumerable<AccountFact> accounts,
            IEnumerable<InstitutionFact> institutions,
            IEnumerable<ListingFact> listings,
            IEnumerable<PortfolioFact> portfolios)
        {
            var reserveAssetId = portfolios.FirstOrDefault()?.ReserveAssetId;

            // A personal index's lines apply to the share its thermostat puts in stocks, in each currency; a currency whose share
            // can't be measured yet waits, and one whose target no blend can reach is flagged and waits.  Every other model is
            // fully invested.
            var shareSet = index is null ? null : shares.FirstOrDefault();
            IReadOnlyDictionary<string, decimal?>? invested = index is null ? null : shareSet?.ByCurrency ?? new Dictionary<string, decimal?>();
            var unreachable = shareSet?.Shares.Values.Where(share => share.IsUnreachable && share.Reason is not null).Select(share => share.Reason!).ToArray() ?? [];

            // A restricted line is sold whatever its weight: zero if it has one, and taken out of the lines left as they are.
            var bySymbol = symbols.ToLookup(symbol => symbol.NodeId, symbol => (symbol.Scheme, symbol.Code));
            var lines = Rebalancing.UnweightedOf(weights, model.ModelId)
                .ToDictionary(assetId => assetId, _ => 1m);
            var unweighted = Rebalancing.WithoutRestricted(lines, pool.Restricted, bySymbol).Where(pair => pair.Value > 0m).Select(pair => pair.Key).ToHashSet();
            var names = tickers.GroupBy(symbol => symbol.NodeId).ToDictionary(group => group.Key, group => group.Min(symbol => symbol.Code)!);

            // A personal index's reserve asset, the portfolio's (none is its broker's cash), checked against the restrictions and
            // against what the trading broker offers.
            ReserveAsset? reserve = null;
            if (index is not null && reserveAssetId is { } reserveId)
            {
                var institutionId = Rebalancing.PrimaryBrokerOf(pool.Tradable, pool.PrimaryAccountId) is { } brokerAccount
                    ? accounts.FirstOrDefault(account => account.AccountId == brokerAccount)?.InstitutionId
                    : null;
                var broker = institutions.FirstOrDefault(institution => institution.InstitutionId == institutionId);
                reserve = Rebalancing.ReserveOf(
                    reserveId,
                    pool.Restricted,
                    bySymbol,
                    broker is null ? null : (broker.Name, broker.SettlementAssetId, listings.Where(listing => listing.InstitutionId == broker.InstitutionId).Select(listing => listing.AssetId).ToHashSet()),
                    names);
            }

            var plan = Rebalancing.Plan(
                pool,
                Rebalancing.WithoutRestricted(Rebalancing.WeightsOf(weights, model.ModelId), pool.Restricted, bySymbol),
                invested,
                positions,
                assets.ToDictionary(asset => asset.AssetId),
                prices.ToDictionary(price => price.AssetId),
                names,
                pool.Tradable.ToDictionary(accountId => accountId, accountId => Rebalancing.OpenQuantities(accountId, orders)),
                model.Band,
                Rebalancing.StartOf(Rebalancing.TradingDay(clock.Now)),
                unweighted,
                reserve);
            return unreachable.Length == 0 ? plan : plan with { Flags = [.. unreachable, .. plan.Flags] };
        }
    }
}
