// <copyright file="ThermostatMeasureRule.cs" company="Tangent Atlas">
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

    /// <summary>
    /// The thermostat's measure (pre-registration §20): a personal index's share in stocks in its currency, from the last 21
    /// daily returns of the stocks its pool actually held (the members at their weights before it held any), and of its
    /// reserve.  It reads closes, the members and the posted lines; and, while the portfolio's run is due, the day's prices
    /// standing in for that day's closes (<see cref="DayPrices"/>).  At any other time a tick doesn't touch it.
    /// </summary>
    [Name("Trading.ThermostatMeasure")]
    public sealed class ThermostatMeasureRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            IndexMemberSet set = default!;
            PortfolioFact portfolio = default!;
            IndexModelFact index = default!;
            PrimaryBroker primary = default!;
            IEnumerable<AssetFact> reserves = default!;
            IEnumerable<SymbolFact> tickers = default!;
            IEnumerable<ClosingPriceFact> closes = default!;
            IEnumerable<DividendFact> dividends = default!;
            IEnumerable<SplitFact> splits = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<PostedLines> posted = default!;
            IEnumerable<DayPrices> today = default!;
            InvestedShare measured = default!;

            this.When()
                .Match(() => set)
                .Match(() => portfolio, candidate => candidate.PortfolioId == set.PortfolioId)
                .Match(() => index, candidate => candidate.ModelId == portfolio.ModelId)
                .Match(() => primary, candidate => candidate.PortfolioId == set.PortfolioId)
                .Query(() => reserves, query => query.Match<AssetFact>(asset => asset.AssetId == portfolio.ReserveAssetId, asset => asset.AssetType != AssetType.Cash).Collect())
                .Query(() => tickers, query => query.Match<SymbolFact>(symbol => symbol.Scheme == SymbolScheme.Ticker).Collect())
                .Query(() => closes, query => query.Match<ClosingPriceFact>(close => close.Currency == primary.SettlementCurrency).Collect())
                .Query(() => dividends, query => query.Match<DividendFact>().Collect())
                .Query(() => splits, query => query.Match<SplitFact>().Collect())
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == set.PortfolioId).Collect())
                .Query(() => assets, query => query.Match<AssetFact>(asset => asset.QuoteCurrency == primary.SettlementCurrency, asset => asset.AssetType != AssetType.Cash).Collect())
                .Query(() => posted, query => query.Match<PostedLines>().Collect())
                .Query(() => today, query => query.Match<DayPrices>(prices => prices.PortfolioId == set.PortfolioId, prices => prices.Closes.Count > 0).Collect())
                .Let(() => measured, () => InvestedShares.Measure(
                    set.PortfolioId,
                    primary.SettlementCurrency,
                    index.VolatilityTarget,
                    TickersOf(set),
                    ReserveTickerOf(reserves, tickers, primary.SettlementCurrency),
                    InvestedShares.WithDayPrices(closes, today),
                    dividends,
                    splits,
                    InvestedShares.HeldOf(posted, members, assets, tickers, portfolio.ReserveAssetId)));

            this.Then()
                .Yield(_ => new ThermostatMeasure(measured));
        }

        private static (string Ticker, decimal Weight)[] TickersOf(IndexMemberSet set) => [.. set.Members.Select(member => (member.Code, member.Weight))];

        private static string? ReserveTickerOf(IEnumerable<AssetFact> reserves, IEnumerable<SymbolFact> tickers, string currency) =>
            reserves.Where(asset => asset.QuoteCurrency == currency)
                .Select(asset => tickers.Where(symbol => symbol.NodeId == asset.AssetId).Select(symbol => symbol.Code).Min())
                .FirstOrDefault();
    }
}
