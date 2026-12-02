// <copyright file="PortfolioBooksSet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Accounting
{
    using System;
    using System.Collections.Generic;

    /// <summary>A portfolio's books in each currency it can be shown in: one history per currency its accounts are measured in.</summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="Books">Its histories, one per currency.</param>
    public sealed record PortfolioBooksSet(Guid PortfolioId, IReadOnlyList<PortfolioHistory> Books);
}
