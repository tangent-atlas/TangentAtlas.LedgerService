// <copyright file="MarketIndexesDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System.Collections.Generic;

    /// <summary>The indexes with rankings kept: what a personal index may be ranked by.</summary>
    /// <param name="IndexCodes">The index codes, in order ("TA500").</param>
    public sealed record MarketIndexesDto(IReadOnlyList<string> IndexCodes);
}
