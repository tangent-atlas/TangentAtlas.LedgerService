// <copyright file="TargetWeight.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// An asset's target: a fraction of its currency's pool. Every kind of model produces these, and nothing after this layer knows which kind did.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="Fraction">Its target fraction of the pool.</param>
    /// <param name="Band">The smallest trade worth making, as a fraction of the pool.</param>
    /// <param name="IsReserve">Whether it is the reserve asset's (the remainder).</param>
    /// <param name="Cushion">The move to the close its trades are sized for (<see cref="Model.WholeShares.Trade"/>), as a fraction:
    /// the model's band on every day, a rebalance day included, when <paramref name="Band"/> is zero; null for the band.</param>
    public sealed record TargetWeight(Guid PortfolioId, Guid AssetId, string Currency, decimal Fraction, decimal Band, bool IsReserve, decimal? Cushion = null);
}
