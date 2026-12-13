// <copyright file="Allocation.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// An allocation: an instruction to change one asset's quantity in one account, always a balanced pair with the trading
    /// broker's settlement asset (the other leg, equal and opposite in value), so a decision never creates or destroys money.
    /// It exists exactly as long as the imbalance it corrects; its keys are made from what it is, so a recomputed allocation
    /// is the same allocation.
    /// </summary>
    /// <param name="AllocationId">The asset leg's key.</param>
    /// <param name="SettlementAllocationId">The settlement leg's key.</param>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="AccountId">The trading account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="SettlementAssetId">The settlement asset (the other leg).</param>
    /// <param name="Side">Buy or sell.</param>
    /// <param name="Quantity">The shares to buy or sell, in whole shares.</param>
    /// <param name="Placed">The shares open orders will still buy or sell for it.</param>
    /// <param name="Unit">One share's value.</param>
    public sealed record Allocation(
        Guid AllocationId,
        Guid SettlementAllocationId,
        Guid PortfolioId,
        Guid AccountId,
        Guid AssetId,
        string Currency,
        Guid SettlementAssetId,
        OrderSide Side,
        decimal Quantity,
        decimal Placed,
        decimal Unit)
    {
        /// <summary>Gets the shares not yet sent as orders.</summary>
        public decimal Unplaced => this.Quantity - this.Placed;

        /// <summary>Gets the asset leg's value: positive for a buy, negative for a sale.</summary>
        public decimal Value => (this.Side == OrderSide.Buy ? 1m : -1m) * this.Quantity * this.Unit;

        /// <summary>Gets the settlement leg's value: equal and opposite.</summary>
        public decimal SettlementValue => -this.Value;

        /// <summary>The keys of an allocation's two legs, from what it is.</summary>
        /// <param name="portfolioId">The portfolio.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="assetId">The asset.</param>
        /// <param name="side">The side.</param>
        /// <returns>The asset leg's key and the settlement leg's.</returns>
        public static (Guid Asset, Guid Settlement) KeysOf(Guid portfolioId, Guid accountId, Guid assetId, OrderSide side) =>
            (SecurityKeys.Named("Allocation", portfolioId, accountId, assetId, side, "Asset"), SecurityKeys.Named("Allocation", portfolioId, accountId, assetId, side, "Settlement"));
    }
}
