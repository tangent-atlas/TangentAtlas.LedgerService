// <copyright file="Allocation.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// An allocation the ledger's rules hold: a change to one asset's quantity in one account, a balanced pair with the
    /// broker's settlement asset.  It lasts as long as the imbalance it corrects.
    /// </summary>
    /// <param name="AllocationId">The asset leg's key.</param>
    /// <param name="SettlementAllocationId">The settlement leg's key.</param>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="AccountId">The trading account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="SettlementAssetId">The settlement asset.</param>
    /// <param name="Side">Buy or sell.</param>
    /// <param name="Quantity">The shares.</param>
    /// <param name="Placed">The shares open orders carry.</param>
    /// <param name="Unplaced">The shares not yet ordered.</param>
    /// <param name="Unit">One share's value.</param>
    /// <param name="Value">The asset leg's value.</param>
    /// <param name="SettlementValue">The settlement leg's value: equal and opposite.</param>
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
        decimal Unplaced,
        decimal Unit,
        decimal Value,
        decimal SettlementValue);
}
