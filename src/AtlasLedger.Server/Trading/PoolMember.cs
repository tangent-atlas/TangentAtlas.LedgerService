// <copyright file="PoolMember.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// An account a portfolio's model governs: every active account beneath it whose nearest portfolio with a model is this one, read-only included. Read-only accounts count toward the targets and are never traded.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="ModelId">Its model.</param>
    /// <param name="AccountId">The account.</param>
    /// <param name="IsTradable">Whether the model may trade it (a brokerage account that isn't read-only).</param>
    public sealed record PoolMember(Guid PortfolioId, Guid ModelId, Guid AccountId, bool IsTradable);
}
