// <copyright file="Balance.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// How far an asset is from its target in whole shares: target shares (rounded to the nearest share, ties to even) less everything the pool holds. Sales are limited to what the trading account holds.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="AccountId">The trading account.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="SettlementAssetId">The settlement asset.</param>
    /// <param name="Unit">One share's value: price × quantity factor × price factor.</param>
    /// <param name="TargetShares">The whole shares held once the trade is made (&lt;see cref="WholeShares.Trade"/&gt;).</param>
    /// <param name="Held">What the pool holds.</param>
    /// <param name="Quantity">The change the trading account makes: positive buys, negative sells.</param>
    /// <param name="Placed">What open orders will still buy (positive) or sell (negative).</param>
    /// <param name="Unreachable">Shares the trading account can't sell (held in accounts that aren't traded).</param>
    /// <param name="Minimum">The band in money: the smallest trade worth making.</param>
    public sealed record Balance(Guid PortfolioId, Guid AccountId, Guid AssetId, string Currency, Guid SettlementAssetId, decimal Unit, decimal TargetShares, decimal Held, decimal Quantity, decimal Placed, decimal Unreachable, decimal Minimum);
}
