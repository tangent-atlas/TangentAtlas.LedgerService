// <copyright file="CompanyAssetsRule.cs" company="Tangent Atlas">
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

    /// <summary>
    /// Creates the rows of a company an index holds that the household has no asset for yet: its node, asset, equity and
    /// ticker, keyed on its CIK and the currency (state-machine design §8).  Nothing is matched on the ticker: a listing whose
    /// ticker already names another asset is left alone, and a breach says so.  One decision for every company missing, so
    /// two portfolios holding the same company create it once.
    /// </summary>
    [Name("Trading.CompanyAssets")]
    public sealed class CompanyAssetsRule : Rule
    {
        /// <summary>The companies to create: members with no asset whose ticker names no other asset.</summary>
        /// <param name="sets">Every portfolio's members.</param>
        /// <param name="assets">The assets.</param>
        /// <param name="symbols">The ticker symbols.</param>
        /// <returns>The companies, one per asset key.</returns>
        public static IReadOnlyList<IndexMember> MissingOf(IEnumerable<IndexMemberSet> sets, IEnumerable<AssetFact> assets, IEnumerable<SymbolFact> symbols)
        {
            ArgumentNullException.ThrowIfNull(sets);
            ArgumentNullException.ThrowIfNull(assets);
            ArgumentNullException.ThrowIfNull(symbols);
            var known = assets.Select(asset => asset.AssetId).ToHashSet();
            var taken = symbols.Select(symbol => (symbol.Code.ToUpperInvariant(), symbol.Currency)).ToHashSet();
            return sets
                .SelectMany(set => set.Members)
                .Where(member => !known.Contains(member.AssetId) && !taken.Contains((member.Code.ToUpperInvariant(), member.Currency)))
                .DistinctBy(member => member.AssetId)
                .OrderBy(member => member.AssetId)
                .ToArray();
        }

        /// <summary>Writes a company's rows.</summary>
        /// <param name="transaction">The cycle's transaction.</param>
        /// <param name="member">The company.</param>
        public static void Create(LedgerTransaction transaction, IndexMember member)
        {
            ArgumentNullException.ThrowIfNull(member);
            var name = member.Name.Length > 64 ? member.Name[..64] : member.Name;
            transaction.InsertNode(new Node { NodeId = member.AssetId, NodeType = NodeType.Asset, NodeStatus = NodeStatus.Active, DisplayName = member.Code.Length > 32 ? member.Code[..32] : member.Code, FullName = name });
            transaction.InsertAsset(new Asset { AssetId = member.AssetId, AssetType = AssetType.Equity, QuoteCurrency = member.Currency, QuantityFactor = 1m, PriceFactor = 1m });
            transaction.InsertEquity(new Equity { AssetId = member.AssetId, EquityType = EquityType.CommonStock });
            transaction.InsertSymbol(new Symbol { Scheme = SymbolScheme.Ticker, Code = member.Code, Currency = member.Currency, NodeId = member.AssetId });
        }

        /// <inheritdoc/>
        public override void Define()
        {
            IEnumerable<IndexMemberSet> sets = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<SymbolFact> symbols = default!;
            IReadOnlyList<IndexMember> missing = default!;
            LedgerRuleActions actions = default!;
            this.Dependency().Resolve(() => actions);

            this.When()
                .Query(() => sets, query => query.Match<IndexMemberSet>().Collect())
                .Query(() => assets, query => query.Match<AssetFact>().Collect())
                .Query(() => symbols, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Let(() => missing, () => MissingOf(sets, assets, symbols))
                .Having(() => missing.Count > 0);

            this.Then()
                .Do(_ => CreateAll(actions, missing));
        }

        private static void CreateAll(LedgerRuleActions actions, IReadOnlyList<IndexMember> members) =>
            actions.Add(transaction =>
            {
                foreach (var member in members)
                {
                    Create(transaction, member);
                }
            });
    }
}
