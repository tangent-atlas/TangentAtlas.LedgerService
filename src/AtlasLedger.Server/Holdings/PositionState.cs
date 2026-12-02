// <copyright file="PositionState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// A holding: what the posted lines for an account and an asset add up to.  Derived state, never persisted.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="AssetType">The asset's type.</param>
    /// <param name="QuoteCurrency">The currency the asset's price is quoted in.</param>
    /// <param name="QuantityFactor">The units one quantity stands for.</param>
    /// <param name="PriceFactor">The units a quoted price stands for.</param>
    /// <param name="Quantity">The quantity held: shares, units of currency, face value, contracts.</param>
    /// <param name="CostBasis">The cost of what is held, in the security's own currency (QuoteCurrency); null when an opening balance came without one.</param>
    /// <param name="IsOverridden">True when an override in force set the quantity.</param>
    /// <param name="LastEffectiveTime">The effective time of the last line folded.</param>
    /// <param name="LineCount">How many lines were folded.</param>
    public sealed record PositionState(
        Guid AccountId,
        Guid AssetId,
        AssetType AssetType,
        string QuoteCurrency,
        decimal QuantityFactor,
        decimal PriceFactor,
        decimal Quantity,
        decimal? CostBasis,
        bool IsOverridden,
        DateTimeOffset LastEffectiveTime,
        int LineCount);
}
