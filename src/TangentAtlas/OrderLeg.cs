// <copyright file="OrderLeg.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text.Json.Serialization;

    /// <summary>One leg of an order: an asset, what to do with it, and each account's share.  A stock order has one leg; an
    /// option spread several.</summary>
    /// <param name="LegId">Its number in the order.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Instruction">What to do.</param>
    /// <param name="Allocations">Each account's share; the leg's quantity is their sum.</param>
    /// <param name="PositionEffect">Whether it opens or closes.</param>
    public sealed record OrderLeg(int LegId, Guid AssetId, Instruction Instruction, IReadOnlyList<AllocationItem> Allocations, PositionEffect? PositionEffect = null)
    {
        /// <summary>Gets the leg's quantity.</summary>
        [JsonIgnore]
        public decimal Quantity => this.Allocations.Sum(allocation => allocation.Quantity);
    }
}
