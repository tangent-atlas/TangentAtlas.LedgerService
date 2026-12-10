// <copyright file="IndexMember.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;

    /// <summary>
    /// A company a personal index holds for a portfolio, and its weight among the members (before the thermostat).
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="ModelId">The model.</param>
    /// <param name="Cik">The company's CIK.</param>
    /// <param name="Code">The listing it is held through.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Rank">Its rank in the ranking.</param>
    /// <param name="Weight">Its weight among the members.</param>
    /// <param name="Currency">The currency it is held in: the primary broker's settlement currency.</param>
    /// <param name="AssetId">Its asset's key (from its CIK and the currency).</param>
    public sealed record IndexMember(Guid PortfolioId, Guid ModelId, string Cik, string Code, string Name, int Rank, decimal Weight, string Currency, Guid AssetId);
}
