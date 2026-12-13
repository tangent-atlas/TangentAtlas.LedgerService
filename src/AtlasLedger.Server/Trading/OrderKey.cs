// <copyright file="OrderKey.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Model;

    /// <summary>What one order is for: the allocations of one account, asset and side go out as one order.</summary>
    /// <param name="AccountId">The trading account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Side">Buy or sell.</param>
    public sealed record OrderKey(Guid AccountId, Guid AssetId, OrderSide Side)
    {
        /// <summary>The order's key on a trading day: one order per account, asset and side a day.</summary>
        /// <param name="tradingDay">The trading day.</param>
        /// <returns>The order's key.</returns>
        public Guid OrderIdOn(DateOnly tradingDay) => SecurityKeys.Named("Order", this.AccountId, this.AssetId, this.Side, tradingDay.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }
}
