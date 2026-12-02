// <copyright file="PriceRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// The price of an asset, cash included, in its quote currency: the latest price published for any of its symbols in
    /// that currency (a ticker's from the market feed; a currency's from the initial prices), else the price of its last
    /// purchase or sale in any of the tenant's accounts.
    /// </summary>
    [Name("Holdings.Price")]
    public sealed class PriceRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AssetFact asset = default!;
            IEnumerable<SymbolFact> symbols = default!;
            IEnumerable<PriceFact> markets = default!;
            IEnumerable<PostedLines> exchanges = default!;

            this.When()
                .Match(() => asset)
                .Query(() => symbols, query => query
                    .Match<SymbolFact>(item => item.NodeId == asset.AssetId)
                    .Collect())
                .Query(() => markets, query => query
                    .Match<PriceFact>(item => item.Currency == asset.QuoteCurrency, item => symbols.Any(symbol => symbol.Scheme == item.Scheme && symbol.Code == item.Code))
                    .Collect())
                .Query(() => exchanges, query => query
                    .Match<PostedLines>(item => item.Lines.Any(line => line.AssetId == asset.AssetId && HoldingFold.Exchanges.Contains(line.Kind)))
                    .Collect())
                .Having(() => markets.Any(market => market.Last > 0m) || exchanges.Any());
            this.Then()
                .Yield(_ => HoldingFold.Price(
                    asset,
                    markets.Where(market => market.Last > 0m).OrderByDescending(market => market.AsOf).FirstOrDefault(),
                    exchanges.SelectMany(posted => posted.Lines).Where(line => line.AssetId == asset.AssetId && HoldingFold.Exchanges.Contains(line.Kind)))!);
        }
    }
}
