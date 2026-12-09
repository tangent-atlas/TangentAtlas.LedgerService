// <copyright file="CashShareSet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// A portfolio's share in stocks under its personal index, in each currency its model names a security in
    /// (<c>model-rules.md</c> addition D): each currency's weights are a portfolio of their own, measured on their own, and
    /// blended with the portfolio's own reserve asset.
    /// </summary>
    /// <param name="PortfolioId">The portfolio the model governs.</param>
    /// <param name="Shares">The share in each currency.</param>
    public sealed record CashShareSet(Guid PortfolioId, IReadOnlyDictionary<string, CashShare> Shares)
    {
        /// <summary>Gets each currency's share; null where it can't be measured yet.</summary>
        public IReadOnlyDictionary<string, decimal?> ByCurrency => this.Shares.ToDictionary(pair => pair.Key, pair => pair.Value.Share, StringComparer.Ordinal);
    }
}
