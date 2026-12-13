// <copyright file="TradingAccountRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Derives the account that trades each currency of a pool: the primary broker, for each currency it holds.  The other leg
    /// of its allocations is the broker's settlement asset in its settlement currency, and that currency's cash in any other:
    /// a purchase is paid in the currency that prices it.
    /// </summary>
    [Name("Trading.TradingAccount")]
    public sealed class TradingAccountRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PrimaryBroker primary = default!;
            IGrouping<string, PositionState> currency = default!;
            IEnumerable<CashFact> cash = default!;
            Guid? settlement = default;

            this.When()
                .Match(() => primary)
                .Query(() => currency, query => query
                    .Match<PositionState>(position => position.AccountId == primary.AccountId, position => position.Quantity != 0m)
                    .GroupBy(position => position.QuoteCurrency))
                .Query(() => cash, query => query.Match<CashFact>().Collect())
                .Let(() => settlement, () => currency.Key == primary.SettlementCurrency ? primary.SettlementAssetId : cash.Where(item => item.CurrencyCode == currency.Key).Select(item => (Guid?)item.AssetId).Min())
                .Having(() => settlement != null);

            this.Then()
                .Yield(_ => new TradingAccount(primary.PortfolioId, currency.Key, primary.AccountId, settlement!.Value));
        }
    }
}
