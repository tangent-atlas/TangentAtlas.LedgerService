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
    /// A pool's targets in each currency its primary broker trades, from its model's Weight rows and nothing else (founder,
    /// December 11, 2026): every kind of model meets here as saved rows, whoever wrote them (the customer, or the ledger for a
    /// personal index), and nothing after this knows which kind it was.  It never reads a ranking, the thermostat or a price.
    /// On the model's rebalance day, until its run is over, every holding is traded to its weight, whatever the band;
    /// the band is still the cushion its trades are sized with.
    /// </summary>
    [Name("Trading.TargetSet")]
    public sealed class TargetSetRule : Rule
    {
        /// <summary>The targets of a pool in a currency.</summary>
        /// <param name="trading">The currency's trading account.</param>
        /// <param name="portfolio">The portfolio.</param>
        /// <param name="model">Its model.</param>
        /// <param name="lines">Its lines (its Weight rows).</param>
        /// <param name="members">The pool's accounts.</param>
        /// <param name="positions">The holdings in the currency.</param>
        /// <param name="assets">The assets.</param>
        /// <param name="tickers">The ticker symbols.</param>
        /// <param name="restricted">The portfolio's restrictions.</param>
        /// <param name="window">The trading window.</param>
        /// <returns>The targets; null when nothing in the currency is to be traded.</returns>
        public static TargetSet? TargetsOf(
            TradingAccount trading,
            PortfolioFact portfolio,
            ModelFact model,
            IEnumerable<ModelLine> lines,
            IEnumerable<PoolMember> members,
            IEnumerable<PositionState> positions,
            IEnumerable<AssetFact> assets,
            IEnumerable<SymbolFact> tickers,
            RestrictedSet restricted,
            TradingWindowFact window)
        {
            ArgumentNullException.ThrowIfNull(trading);
            ArgumentNullException.ThrowIfNull(portfolio);
            ArgumentNullException.ThrowIfNull(model);
            ArgumentNullException.ThrowIfNull(restricted);

            // On a rebalance day no trade is too small, but each is still sized to be paid for at the close (pre-registration §12:
            // the cushion holds on every day, rebalance days included).
            var band = TradingWindow.IsRebalanceDue(model.RebalanceDay, window) ? 0m : model.Band;
            var accounts = members.Select(member => member.AccountId).ToHashSet();
            var held = positions.Where(position => accounts.Contains(position.AccountId) && position.Quantity != 0m).Select(position => position.AssetId).Distinct();
            var restrictedAssets = tickers.Where(symbol => restricted.Keys.Contains(RestrictedSetRule.KeyOf(symbol.Scheme, symbol.Code))).Select(symbol => symbol.NodeId).ToHashSet();
            return Targets.For(trading, band, lines, 1m, held, assets.ToDictionary(asset => asset.AssetId), restrictedAssets.Contains, portfolio.ReserveAssetId, model.Band);
        }

        /// <inheritdoc/>
        public override void Define()
        {
            TradingAccount trading = default!;
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            RestrictedSet restricted = default!;
            TradingWindowFact window = default!;
            IEnumerable<ModelLine> lines = default!;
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
                .Match(() => window)
                .Query(() => lines, query => query.Match<ModelLine>(line => line.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.QuoteCurrency == trading.Currency).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Let(() => targets, () => TargetsOf(trading, portfolio, model, lines, members, positions, assets, tickers, restricted, window))
                .Having(() => targets != null);

            this.Then()
                .Yield(_ => targets!);
        }
    }
}
