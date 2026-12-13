// <copyright file="IndexModelWeightsRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A personal index decides its model's weights (founder, December 11, 2026): from its members (the ranking in force less
    /// the restrictions) and the thermostat's share.  This is the only rule that reads the ranking or the thermostat for
    /// trading; the targets come from the rows it writes.  It decides, and the cycle writes what it settled on, never a rule's
    /// action, which can fire on a state the cycle only passes through.  It waits until every member has an asset, and decides
    /// nothing for a model that governs more than one portfolio.  Nor before the market history is loaded (no closes in the
    /// members' currency at all, after a restart): the thermostat can't measure then, and that isn't a decision of no share,
    /// so the rows stay as they were (December 12: a restart cleared them).
    /// </summary>
    [Name("Trading.IndexModelWeights")]
    public sealed class IndexModelWeightsRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            IndexMemberSet set = default!;
            PortfolioFact portfolio = default!;
            ModelFact model = default!;
            RestrictedSet restricted = default!;
            IEnumerable<InvestedShare> shares = default!;
            IEnumerable<WeightFact> stored = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<SymbolFact> tickers = default!;
            IReadOnlyList<Weight>? wanted = default;

            this.When()
                .Match(() => set, candidate => candidate.Members.Count > 0)
                .Match(() => portfolio, candidate => candidate.PortfolioId == set.PortfolioId)
                .Match(() => model, candidate => candidate.ModelId == portfolio.ModelId, candidate => candidate.ModelKind == ModelKind.ConstantWeightIndex || candidate.ModelKind == ModelKind.IndexWeightIndex)
                .Not<PortfolioFact>(other => other.ModelId == model.ModelId, other => other.PortfolioId != portfolio.PortfolioId)
                .Match(() => restricted, candidate => candidate.PortfolioId == portfolio.PortfolioId)
                .Query(() => shares, query => query.Match<InvestedShare>(share => share.PortfolioId == portfolio.PortfolioId).Collect())
                .Query(() => stored, query => query.Match<WeightFact>(row => row.ModelId == model.ModelId).Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Exists<ClosingPriceFact>(close => close.Currency == set.Members[0].Currency)
                .Let(() => wanted, () => WantedOf(set, model, portfolio, restricted, shares, stored, assets, tickers))
                .Having(() => wanted != null);

            this.Then()
                .Yield(_ => new IndexModelWeightsDecision(portfolio.PortfolioId, model, wanted!, stored.ToArray()));
        }

        private static IReadOnlyList<Weight>? WantedOf(IndexMemberSet set, ModelFact model, PortfolioFact portfolio, RestrictedSet restricted, IEnumerable<InvestedShare> shares, IEnumerable<WeightFact> stored, IEnumerable<AssetFact> assets, IEnumerable<SymbolFact> tickers)
        {
            var currency = set.Members[0].Currency;
            var known = assets.ToDictionary(asset => asset.AssetId);
            if (set.Members.Any(member => !known.ContainsKey(member.AssetId)) || (portfolio.ReserveAssetId is { } reserve && !known.ContainsKey(reserve)))
            {
                return null;   // the company assets rule creates them first
            }

            // No decision in the members' currency yet: change nothing.  A decision of no share (too few closes, no blend
            // reaching the target) is a decision: then it holds no rows.
            if (shares.FirstOrDefault(item => item.Currency == currency) is not { } share)
            {
                return null;
            }

            var zeros = tickers
                .Where(symbol => restricted.Keys.Contains(RestrictedSetRule.KeyOf(symbol.Scheme, symbol.Code)))
                .Select(symbol => symbol.NodeId)
                .Where(assetId => known.TryGetValue(assetId, out var asset) && asset.AssetType != AssetType.Cash && asset.QuoteCurrency == currency);
            return IndexModelWeights.Wanted(model.ModelId, set.Members, share, stored, zeros, portfolio.ReserveAssetId);
        }
    }
}
