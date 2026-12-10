// <copyright file="ModelLine.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// A line of a model for a portfolio: a security and its fraction of its currency's pool (none: left as it is), restrictions applied. A personal index's lines come from the ranking.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="ModelId">The model.</param>
    /// <param name="AssetId">The asset.</param>
    /// <param name="Currency">Its currency.</param>
    /// <param name="Fraction">Its fraction; null leaves the holding as it is.</param>
    /// <param name="IsCash">Whether the line is a currency's own (its fraction a minimum).</param>
    /// <param name="IsIndex">Whether a personal index's ranking wrote it.</param>
    public sealed record ModelLine(Guid PortfolioId, Guid ModelId, Guid AssetId, string Currency, decimal? Fraction, bool IsCash, bool IsIndex);
}
