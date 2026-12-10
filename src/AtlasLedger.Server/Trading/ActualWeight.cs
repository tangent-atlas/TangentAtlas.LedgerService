// <copyright file="ActualWeight.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// An asset's weight now: its holdings across the pool plus its open allocations, over the pool's value. The same rule for every asset, cash included.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="Weight">Its weight.</param>
    public sealed record ActualWeight(Guid PortfolioId, Guid AssetId, string Currency, decimal Weight);
}
