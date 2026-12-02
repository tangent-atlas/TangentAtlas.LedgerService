// <copyright file="BrokerOrderRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Brokers
{
    using System;
    using System.Collections.Generic;
    using System.Security.Cryptography;
    using System.Text;
    using AtlasLedger.Model;

    /// <summary>
    /// A broker order as the router hands it to a broker: what to trade, where, and how.
    /// </summary>
    /// <param name="TenantId">The tenant.</param>
    /// <param name="BrokerOrderId">The broker order's key in the tenant's ledger.</param>
    /// <param name="ClientOrderId">The ID the broker is given, so a retried send is the same order: derived from the tenant
    /// and the broker order, so it is unique across tenants (two tenants may use the same keys; the broker sees one account
    /// of orders for all of them).  A broker adapter keys everything it knows about an order on this.</param>
    /// <param name="Legs">Its legs: one for a stock order, several for a spread.</param>
    /// <param name="OrderType">Market or limit.</param>
    /// <param name="LimitPrice">The limit, for a limit order.</param>
    /// <param name="TimeInForce">How long it stays working.</param>
    /// <param name="BrokerAccount">The account at the broker the order is placed in: the account's identifier there.</param>
    public sealed record BrokerOrderRequest(
        Guid TenantId,
        Guid BrokerOrderId,
        Guid ClientOrderId,
        IReadOnlyList<BrokerLegRequest> Legs,
        OrderType OrderType,
        decimal? LimitPrice,
        TimeInForce TimeInForce,
        string BrokerAccount)
    {
        /// <summary>
        /// The ID a broker is given for a broker order: unique across tenants, since tenants share nothing and may use the
        /// same keys, while a broker sees the orders of all of them (a name-based UUID, version 8, SHA-256).
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="brokerOrderId">The broker order's key in the tenant.</param>
        /// <returns>The ID.</returns>
        public static Guid ClientOrderIdFor(Guid tenantId, Guid brokerOrderId)
        {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"tangent-atlas/client-order/{tenantId:N}/{brokerOrderId:N}"));
            hash[6] = (byte)((hash[6] & 0x0F) | 0x80);
            hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
            return new Guid(hash.AsSpan(0, 16), bigEndian: true);
        }
    }
}
