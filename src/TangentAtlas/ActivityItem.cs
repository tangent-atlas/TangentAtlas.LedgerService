// <copyright file="ActivityItem.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// One movement of an asset in an account: an item of an account-activity event.  Cash is an asset like any other.
    /// </summary>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Quantity">How much, signed: received positive, given negative.</param>
    /// <param name="Amount">Its value in the account's currency, signed like the quantity; null if not known (an opening
    /// balance without cost).</param>
    /// <param name="Price">The price it moved at, if any.</param>
    /// <param name="PositionEffect">Whether it opens or closes a position.</param>
    /// <param name="FeeType">Marks a fee item, and what kind.</param>
    public sealed record ActivityItem(Guid AssetId, decimal Quantity, decimal? Amount, decimal? Price = null, PositionEffect? PositionEffect = null, FeeType? FeeType = null);
}
