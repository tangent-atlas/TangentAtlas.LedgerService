// <copyright file="TradingAccount.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// The one account that trades a currency of a pool: the primary broker, for each currency it holds. Every other account is counted, never traded.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="AccountId">The primary broker's account.</param>
    /// <param name="SettlementAssetId">The settlement asset of the allocations' other legs.</param>
    public sealed record TradingAccount(Guid PortfolioId, string Currency, Guid AccountId, Guid SettlementAssetId);
}
