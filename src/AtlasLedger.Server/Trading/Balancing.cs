// <copyright file="Balancing.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using AtlasLedger.Server.Orders;

    /// <summary>
    /// The balancing rule's arithmetic (state-machine design §4): the target in whole shares, rounded to the nearest share
    /// with ties to the even share, less what the pool holds.  A sale never exceeds what the trading account holds; the rest
    /// is a breach.  A target is only as large as the trading account can pay for (<see cref="Reach"/>).
    /// </summary>
    public static class Balancing
    {
        /// <summary>How far an asset is from its target.</summary>
        /// <param name="target">The target.</param>
        /// <param name="trading">The currency's trading account.</param>
        /// <param name="poolValue">The pool's value in the currency.</param>
        /// <param name="unit">One share's value: price × quantity factor × price factor.</param>
        /// <param name="positions">The asset's positions across the pool.</param>
        /// <param name="orders">The tenant's orders.</param>
        /// <param name="heldBack">What failed trades not yet cleared still stand for in the asset, signed (state-machine design
        /// §15): counted as placed, so the asset isn't traded again until the person clears them.</param>
        /// <param name="reach">How much of the pool's targets the trading account can pay for; null for all of them.</param>
        /// <returns>The balance; null when the asset can't be valued.</returns>
        public static Balance? Of(TargetWeight target, TradingAccount trading, decimal poolValue, decimal unit, IEnumerable<PositionState> positions, IEnumerable<OrderState> orders, decimal heldBack = 0m, Reach? reach = null)
        {
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(trading);
            ArgumentNullException.ThrowIfNull(positions);
            ArgumentNullException.ThrowIfNull(orders);
            if (unit <= 0m || poolValue < 0m)
            {
                return null;
            }

            var positionList = positions.Where(position => position.AssetId == target.AssetId).ToArray();
            var held = positionList.Sum(position => position.Quantity);
            var tradingHeld = positionList.Where(position => position.AccountId == trading.AccountId).Sum(position => position.Quantity);
            var fraction = reach is null || poolValue == 0m ? target.Fraction : reach.Limit(target, Math.Max(0m, held - tradingHeld) * unit / poolValue).Fraction;
            var quantity = WholeShares.Trade((fraction * poolValue / unit) - held, held, target.Cushion ?? target.Band);
            var targetShares = held + quantity;
            var unreachable = 0m;
            if (quantity < 0m && -quantity > Math.Max(0m, tradingHeld))
            {
                unreachable = -quantity - Math.Max(0m, tradingHeld);
                quantity = -Math.Max(0m, tradingHeld);
            }

            return new Balance(target.PortfolioId, trading.AccountId, target.AssetId, target.Currency, trading.SettlementAssetId, unit, targetShares, held, quantity, PlacedOf(orders, trading.AccountId, target.AssetId) + heldBack, unreachable, target.Band * poolValue);
        }

        /// <summary>What working orders will still buy (positive) or sell (negative) of an asset in an account.</summary>
        /// <param name="orders">The orders.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="assetId">The asset.</param>
        /// <returns>The signed quantity.</returns>
        public static decimal PlacedOf(IEnumerable<OrderState> orders, Guid accountId, Guid assetId)
        {
            ArgumentNullException.ThrowIfNull(orders);
            return orders
                .Where(order => order.IsWorking)
                .SelectMany(order => order.Legs)
                .Where(leg => leg.AssetId == assetId)
                .Sum(leg => (leg.Side == OrderSide.Buy ? 1m : -1m) * leg.Allocations.Where(allocation => allocation.AccountId == accountId).Sum(allocation => allocation.Remaining));
        }

        /// <summary>
        /// The allocation a balance calls for: the whole change when what isn't yet placed is worth trading (outside the band),
        /// else only what is already placed.  None when there is nothing to change or to wait for.
        /// </summary>
        /// <param name="balance">The balance.</param>
        /// <returns>The allocation; null when the asset is balanced.</returns>
        public static Allocation? AllocationOf(Balance balance)
        {
            ArgumentNullException.ThrowIfNull(balance);
            var gap = balance.Quantity - balance.Placed;
            var quantity = Math.Abs(gap * balance.Unit) >= balance.Minimum && gap != 0m ? balance.Quantity : balance.Placed;
            if (quantity == 0m)
            {
                return null;
            }

            var side = quantity > 0m ? OrderSide.Buy : OrderSide.Sell;
            var placed = Math.Sign(balance.Placed) == Math.Sign(quantity) ? Math.Min(Math.Abs(balance.Placed), Math.Abs(quantity)) : 0m;
            var (assetKey, settlementKey) = Allocation.KeysOf(balance.PortfolioId, balance.AccountId, balance.AssetId, side);
            return new Allocation(assetKey, settlementKey, balance.PortfolioId, balance.AccountId, balance.AssetId, balance.Currency, balance.SettlementAssetId, side, Math.Abs(quantity), placed, balance.Unit);
        }
    }
}
