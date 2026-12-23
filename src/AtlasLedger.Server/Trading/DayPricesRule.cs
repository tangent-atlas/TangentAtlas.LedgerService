// <copyright file="DayPricesRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// Gathers a personal index's prices when its run is due (<see cref="DayPrices"/>).  Apart from the thermostat's measure, and
    /// after the rules that read prices, so a batch of quotes is measured once, not quote by quote.
    /// </summary>
    [Name("Trading.DayPrices")]
    [Priority(-10)]
    public sealed class DayPricesRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            RunDue due = default!;
            IndexMemberSet set = default!;
            PortfolioFact portfolio = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<AssetFact> reserves = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<SymbolFact> tickers = default!;
            IEnumerable<EffectivePrice> prices = default!;

            this.When()
                .Match(() => due)
                .Match(() => set, candidate => candidate.PortfolioId == due.PortfolioId, candidate => candidate.Members.Count > 0)
                .Match(() => portfolio, candidate => candidate.PortfolioId == due.PortfolioId)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == due.PortfolioId).Collect())
                .Query(() => reserves, query => query.Match<AssetFact>(asset => asset.AssetId == portfolio.ReserveAssetId, asset => asset.AssetType != AssetType.Cash).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.QuoteCurrency == due.Currency, position => position.AssetType != AssetType.Cash).Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>(price => price.Currency == due.Currency, price => price.Source == PriceSource.Market).Collect());

            this.Then()
                .Yield(_ => PricesOf(due, set, members, reserves, positions, tickers, prices));
        }

        // Without every price, the day's prices are an empty list: the measure is then as of the last close.
        private static DayPrices PricesOf(RunDue due, IndexMemberSet set, IEnumerable<PoolMember> members, IEnumerable<AssetFact> reserves, IEnumerable<PositionState> positions, IEnumerable<SymbolFact> tickers, IEnumerable<EffectivePrice> prices)
        {
            var accounts = members.Select(member => member.AccountId).ToHashSet();
            return DayPrices.Of(due, set.Members, reserves, positions.Where(position => accounts.Contains(position.AccountId)), tickers, prices) ?? new DayPrices(due.PortfolioId, due.Day, []);
        }
    }
}
