// <copyright file="TargetSetRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Portfolios;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A pool's targets in each currency its primary broker trades.  Every kind of model ends here, and nothing after this
    /// knows which kind it was.  It reads the lines, the members, the thermostat and what the pool holds, never prices.
    /// </summary>
    [Name("Trading.TargetSet")]
    public sealed class TargetSetRule : Rule
    {
        /// <summary>The targets of a pool in a currency.</summary>
        /// <param name="trading">The currency's trading account.</param>
        /// <param name="portfolio">The portfolio.</param>
        /// <param name="model">Its model.</param>
        /// <param name="lines">Its explicit lines.</param>
        /// <param name="memberSets">Its index members (none, or one).</param>
        /// <param name="shares">Its thermostat (none, or one).</param>
        /// <param name="members">The pool's accounts.</param>
        /// <param name="positions">The holdings in the currency.</param>
        /// <param name="assets">The assets.</param>
        /// <param name="tickers">The ticker symbols.</param>
        /// <param name="restricted">The portfolio's restrictions.</param>
        /// <returns>The targets; null when nothing in the currency is to be traded.</returns>
        public static TargetSet? TargetsOf(
            TradingAccount trading,
            PortfolioFact portfolio,
            ModelFact model,
            IEnumerable<ModelLine> lines,
            IEnumerable<IndexMemberSet> memberSets,
            IEnumerable<InvestedShare> shares,
            IEnumerable<PoolMember> members,
            IEnumerable<PositionState> positions,
            IEnumerable<AssetFact> assets,
            IEnumerable<SymbolFact> tickers,
            RestrictedSet restricted)
        {
            ArgumentNullException.ThrowIfNull(trading);
            ArgumentNullException.ThrowIfNull(portfolio);
            ArgumentNullException.ThrowIfNull(model);
            ArgumentNullException.ThrowIfNull(restricted);
            IReadOnlyList<ModelLine> modelLines;
            decimal share;
            var band = model.Band;
            if (model.ModelKind is ModelKind.ConstantWeightIndex or ModelKind.IndexWeightIndex)
            {
                // No ranking, no members: no targets, nothing traded, and no error.  No measure: nothing in the currency trades.
                if (memberSets.FirstOrDefault() is not { } set || shares.FirstOrDefault(item => item.Currency == trading.Currency) is not { Share: { } invested })
                {
                    return null;
                }

                modelLines = [.. set.Members.Select(member => new ModelLine(portfolio.PortfolioId, model.ModelId, member.AssetId, member.Currency, member.Weight, false, true))];
                share = invested;

                // §20: past the thermostat's band, or on a rebalance day, every holding is traded to its target.
                band = shares.First(item => item.Currency == trading.Currency).TradeAll ? 0m : band;
            }
            else
            {
                modelLines = [.. lines];
                share = 1m;
            }

            var accounts = members.Select(member => member.AccountId).ToHashSet();
            var held = positions.Where(position => accounts.Contains(position.AccountId) && position.Quantity != 0m).Select(position => position.AssetId).Distinct();
            var restrictedAssets = tickers.Where(symbol => restricted.Keys.Contains(RestrictedSetRule.KeyOf(symbol.Scheme, symbol.Code))).Select(symbol => symbol.NodeId).ToHashSet();
            return Targets.For(trading, band, modelLines, share, held, assets.ToDictionary(asset => asset.AssetId), restrictedAssets.Contains, portfolio.ReserveAssetId);
        }

        /// <inheritdoc/>
        public override void Define()
        {
            TradingAccount trading = default!;
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            RestrictedSet restricted = default!;
            IEnumerable<ModelLine> lines = default!;
            IEnumerable<IndexMemberSet> memberSets = default!;
            IEnumerable<InvestedShare> shares = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<SymbolFact> tickers = default!;
            TargetSet? targets = default;

            this.When()
                .Match(() => trading)
                .Match(() => portfolio, candidate => candidate.PortfolioId == trading.PortfolioId)
                .Match(() => model, candidate => candidate.ModelId == portfolio.ModelId, candidate => PortfolioRules.Trades(candidate))
                .Match(() => restricted, candidate => candidate.PortfolioId == trading.PortfolioId)
                .Query(() => lines, query => query.Match<ModelLine>(line => line.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => memberSets, query => query.Match<IndexMemberSet>(set => set.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => shares, query => query.Match<InvestedShare>(share => share.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.QuoteCurrency == trading.Currency).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Let(() => targets, () => TargetsOf(trading, portfolio, model, lines, memberSets, shares, members, positions, assets, tickers, restricted))
                .Having(() => targets != null);

            this.Then()
                .Yield(_ => targets!);
        }
    }
}
