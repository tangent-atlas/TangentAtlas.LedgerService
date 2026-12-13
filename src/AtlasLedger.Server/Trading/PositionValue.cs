// <copyright file="PositionValue.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// A holding's value in its own currency: quantity × quantity factor × price × price factor. A holding with no price has none, and its currency waits.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="Quantity">The quantity held.</param>
    /// <param name="Value">Its value.</param>
    public sealed record PositionValue(Guid AccountId, Guid AssetId, string Currency, decimal Quantity, decimal Value);
}
