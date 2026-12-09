// <copyright file="ReserveAsset.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;

    /// <summary>
    /// A personal index's reserve asset, as a rebalance uses it (<c>model-rules.md</c> rule 3a): the security that holds
    /// whatever the stocks don't take of its currency's pool.
    /// </summary>
    /// <param name="AssetId">The reserve asset.</param>
    /// <param name="Problem">Why it can't be used, in words (restricted, or not offered by the trading broker); null when it
    /// can.  Then its currency isn't traded, and the portfolio is alerted.</param>
    public sealed record ReserveAsset(Guid AssetId, string? Problem = null);
}
