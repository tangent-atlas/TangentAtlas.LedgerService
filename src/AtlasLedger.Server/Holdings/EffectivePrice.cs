// <copyright file="EffectivePrice.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// The price the rules use for an asset, as quoted (per share, per 100 of face value, per option contract's share), in
    /// the asset's quote currency.  Derived state: never persisted.
    /// </summary>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Price">The price.</param>
    /// <param name="Currency">The currency it is in: the asset's quote currency.</param>
    /// <param name="AsOf">When the price was set.</param>
    /// <param name="Source">Where it came from.</param>
    public sealed record EffectivePrice(Guid AssetId, decimal Price, string Currency, DateTimeOffset AsOf, PriceSource Source);
}
