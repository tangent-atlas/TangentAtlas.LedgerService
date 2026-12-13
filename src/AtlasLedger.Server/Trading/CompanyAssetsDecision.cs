// <copyright file="CompanyAssetsDecision.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;

    /// <summary>The index companies the household has no asset for yet, each to be created once.</summary>
    /// <param name="Missing">The companies, one per asset key.</param>
    public sealed record CompanyAssetsDecision(IReadOnlyList<IndexMember> Missing);
}
