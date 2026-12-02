// <copyright file="EdgarCoverCount.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// The shares outstanding a company states on the cover of one filing (10-Q or 10-K), from SEC EDGAR
    /// (<c>dei:EntityCommonStockSharesOutstanding</c>): one count for each class of common stock, as of a day shortly
    /// before the filing.
    /// </summary>
    /// <param name="AsOf">The day the counts are as of.</param>
    /// <param name="Filed">The day the filing was made.</param>
    /// <param name="Form">The form (10-Q, 10-K, 10-K/A).</param>
    /// <param name="Classes">One count for each class, in that class's own units.</param>
    public sealed record EdgarCoverCount(DateOnly AsOf, DateOnly Filed, string Form, IReadOnlyList<decimal> Classes)
    {
        /// <summary>Gets the classes' counts added together.</summary>
        public decimal Total => this.Classes.Sum();
    }
}
