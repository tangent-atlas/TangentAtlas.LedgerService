// <copyright file="PrimaryBroker.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// The account a portfolio's model trades through: the one it names, if tradable; else its only tradable account.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="AccountId">The account.</param>
    /// <param name="SettlementAssetId">Its broker's settlement asset.</param>
    /// <param name="SettlementCurrency">That asset's currency.</param>
    /// <param name="Source">The broker: whose run and cutoff the portfolio trades by.</param>
    public sealed record PrimaryBroker(Guid PortfolioId, Guid AccountId, Guid SettlementAssetId, string SettlementCurrency, EventSource Source);
}
