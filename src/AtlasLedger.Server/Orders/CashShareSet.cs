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
    /// A model's invested share in each currency it names a security in (<c>model-rules.md</c> addition D): each currency's
    /// weights are a portfolio of their own, measured on their own.
    /// </summary>
    /// <param name="ModelId">The model.</param>
    /// <param name="Shares">The share in each currency.</param>
    public sealed record CashShareSet(Guid ModelId, IReadOnlyDictionary<string, CashShare> Shares)
    {
        /// <summary>Gets each currency's share; null where it can't be measured yet.</summary>
        public IReadOnlyDictionary<string, decimal?> ByCurrency => this.Shares.ToDictionary(pair => pair.Key, pair => pair.Value.Share, StringComparer.Ordinal);
    }
}
