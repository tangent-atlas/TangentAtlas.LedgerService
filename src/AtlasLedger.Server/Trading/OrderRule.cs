// <copyright file="OrderRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Events;

    /// <summary>
    /// Writes an order the run decided (state-machine design §7, §15): one market-on-close order for an account, asset and
    /// side, with its broker order, in the cycle's transaction; the order router sends it to the broker only once it is
    /// durable.  Its key is made from the account, asset, side and day, so a run taken again writes nothing twice.
    /// </summary>
    public static class OrderRule
    {
        /// <summary>Writes an order and its broker order.</summary>
        /// <param name="transaction">The cycle's transaction.</param>
        /// <param name="key">What the order is for.</param>
        /// <param name="orderId">Its key.</param>
        /// <param name="quantity">The shares.</param>
        /// <param name="price">One share's value when it was sized, kept with the order.</param>
        /// <param name="now">The time.</param>
        public static void Write(LedgerTransaction transaction, OrderKey key, Guid orderId, decimal quantity, decimal price, DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(key);
            var brokerOrderId = SecurityKeys.Named("BrokerOrder", orderId);
            var transactionId = SecurityKeys.Named("OrderTransaction", orderId);
            var placed = new OrderPlacedEvent
            {
                OrderId = orderId,
                Origin = OrderOrigin.Rebalance,
                Legs = [new OrderLeg(1, key.AssetId, key.Side == OrderSide.Buy ? Instruction.Buy : Instruction.Sell, [new AllocationItem(key.AccountId, quantity)], SizingPrice: price)],
            };
            transaction.InsertEvent(EventRows.Row(placed, orderId, EventSource.Rules, orderId.ToString("N"), now, correlationId: orderId, transactionId: transactionId));
            var sent = new BrokerOrderSentEvent
            {
                OrderId = orderId,
                BrokerOrderId = brokerOrderId,
                AccountId = key.AccountId,
                Legs = [new BrokerLeg(1, quantity)],
                OrderType = OrderType.MarketOnClose,
                TimeInForce = TimeInForce.Day,
            };
            transaction.InsertEvent(EventRows.Row(sent, brokerOrderId, EventSource.Rules, brokerOrderId.ToString("N"), now, correlationId: orderId, causationId: orderId, transactionId: transactionId));
        }
    }
}
