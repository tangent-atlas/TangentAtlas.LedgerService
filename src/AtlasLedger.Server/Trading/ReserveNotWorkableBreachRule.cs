// <copyright file="ReserveNotWorkableBreachRule.cs" company="Tangent Atlas">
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
    using NRules.Fluent.Dsl;

    /// <summary>The reserve asset is restricted, or is cash that isn't the broker's settlement asset.</summary>
    [Name("Breach.ReserveNotWorkable")]
    public sealed class ReserveNotWorkableBreachRule : Rule
    {
        /// <summary>Why a reserve asset can't be used.</summary>
        /// <param name="reserve">The reserve asset.</param>
        /// <param name="primary">The primary broker.</param>
        /// <param name="tickers">Its tickers.</param>
        /// <param name="restricted">The portfolio's restrictions.</param>
        /// <returns>Why; null when it can be.</returns>
        public static string? WhyNot(AssetFact reserve, PrimaryBroker primary, IEnumerable<SymbolFact> tickers, RestrictedSet restricted)
        {
            ArgumentNullException.ThrowIfNull(reserve);
            ArgumentNullException.ThrowIfNull(primary);
            ArgumentNullException.ThrowIfNull(tickers);
            ArgumentNullException.ThrowIfNull(restricted);
            if (reserve.AssetType == AssetType.Cash && reserve.AssetId != primary.SettlementAssetId)
            {
                return "Its reserve asset is cash its primary broker doesn't settle in; the remainder stays in the broker's own cash.";
            }

            var restrictedTicker = tickers.Where(symbol => symbol.NodeId == reserve.AssetId).FirstOrDefault(symbol => restricted.Keys.Contains(RestrictedSetRule.KeyOf(symbol.Scheme, symbol.Code)));
            return restrictedTicker is null ? null : $"Its reserve asset, {restrictedTicker.Code}, is restricted: it is held at a target of zero, and the remainder stays in cash.";
        }

        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            PrimaryBroker primary = default!;
            RestrictedSet restricted = default!;
            AssetFact reserve = default!;
            IEnumerable<SymbolFact> tickers = default!;
            string? reason = default;
            this.When()
                .Match(() => portfolio, candidate => candidate.ReserveAssetId != null)
                .Match(() => primary, candidate => candidate.PortfolioId == portfolio.PortfolioId)
                .Match(() => restricted, candidate => candidate.PortfolioId == portfolio.PortfolioId)
                .Match(() => reserve, candidate => candidate.AssetId == portfolio.ReserveAssetId)
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.NodeId == reserve.AssetId, symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Let(() => reason, () => WhyNot(reserve, primary, tickers, restricted))
                .Having(() => reason != null);
            this.Then()
                .Yield(_ => new Breach(BreachRules.ReserveNotWorkable, portfolio.PortfolioId, AlertSeverity.Warning, "Its reserve asset can't be used.", reason));
        }
    }
}
