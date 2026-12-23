// <copyright file="LegState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;

    /// <summary>One leg of an order.</summary>
    /// <param name="LegId">Its number.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Instruction">What it does.</param>
    /// <param name="Side">Buy or sell.</param>
    /// <param name="Quantity">The sum of its allocations.</param>
    /// <param name="Placed">Working or filled at brokers.</param>
    /// <param name="Unplaced">Not.</param>
    /// <param name="Filled">Filled.</param>
    /// <param name="Unallocated">Fills beyond what the allocations need.</param>
    /// <param name="Fees">Its fees.</param>
    /// <param name="Allocations">Each account's share.</param>
    /// <param name="SizingPrice">One share's value when the rules sized it; null when they didn't.</param>
    public sealed record LegState(int LegId, Guid AssetId, Instruction Instruction, OrderSide Side, decimal Quantity, decimal Placed, decimal Unplaced, decimal Filled, decimal Unallocated, decimal Fees, IReadOnlyList<AllocationState> Allocations, decimal? SizingPrice = null);
}
