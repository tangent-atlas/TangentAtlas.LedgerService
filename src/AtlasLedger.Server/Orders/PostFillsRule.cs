// <copyright file="PostFillsRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Posts an order's fills to its accounts' holdings, by the published allocation rule.  Derived from the fills, so
    /// nothing is written: the fills are the record.
    /// </summary>
    [Name("Orders.PostFills")]
    public sealed class PostFillsRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            OrderPlacedEvent order = default!;
            IEnumerable<ExecutionReportedEvent> fills = default!;
            IEnumerable<AssetFact> assets = default!;
            IEnumerable<CashFact> cash = default!;
            this.When()
                .Match(() => order)
                .Query(() => fills, query => query.Match<ExecutionReportedEvent>(item => item.OrderId == order.OrderId).Collect())
                .Having(() => fills.Any())
                .Query(() => assets, query => query.Match<AssetFact>(item => order.Legs.Any(leg => leg.AssetId == item.AssetId)).Collect())
                .Query(() => cash, query => query.Match<CashFact>().Collect());
            this.Then()
                .Yield(_ => new PostedLines(
                    order.OrderId,
                    OrderBook.Lines(
                        order,
                        fills,
                        assets.ToDictionary(asset => asset.AssetId),
                        cash.GroupBy(item => item.CurrencyCode).ToDictionary(group => group.Key, group => group.First()))));
        }
    }
}
