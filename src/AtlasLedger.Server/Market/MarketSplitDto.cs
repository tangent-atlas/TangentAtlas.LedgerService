// <copyright file="MarketSplitDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>A split, by the date it takes effect.</summary>
    public sealed record MarketSplitDto(DateOnly Date, decimal Ratio);
}
