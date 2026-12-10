// <copyright file="HoldingQuantity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// How much of an asset an account should hold.
    /// </summary>
    /// <param name="AssetId">The asset; not cash.</param>
    /// <param name="Quantity">The quantity it should hold; zero for none.</param>
    public sealed record HoldingQuantity(Guid AssetId, decimal Quantity);
}
