// <copyright file="OrderStateRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Each order's state, from its events: its broker orders, the broker's answers, cancel requests, and any replacement.
    /// </summary>
    [Name("Orders.State")]
    public sealed class OrderStateRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            OrderPlacedEvent order = default!;
            IEnumerable<OrderEvent> events = default!;
            IEnumerable<OrderReplacedEvent> replacements = default!;
            this.When()
                .Match(() => order)
                .Query(() => events, query => query.Match<OrderEvent>(item => item.OrderId == order.OrderId, item => !(item is OrderPlacedEvent)).Collect())
                .Query(() => replacements, query => query.Match<OrderReplacedEvent>(item => item.Replaces == order.OrderId).Collect());
            this.Then()
                .Yield(_ => OrderBook.State(order, events, replacements.OrderBy(OrderBook.ProcessingOrder).FirstOrDefault()));
        }
    }
}
