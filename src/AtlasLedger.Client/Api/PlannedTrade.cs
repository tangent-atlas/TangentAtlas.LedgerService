// <copyright file="PlannedTrade.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// One trade an account's model calls for now.
    /// </summary>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Side">Buy or sell.</param>
    /// <param name="Quantity">How many units.</param>
    public sealed record PlannedTrade(Guid AssetId, OrderSide Side, decimal Quantity);
}
