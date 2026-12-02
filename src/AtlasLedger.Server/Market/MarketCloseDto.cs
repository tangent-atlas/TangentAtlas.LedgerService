// <copyright file="MarketCloseDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>A close: the price as traded that day.</summary>
    public sealed record MarketCloseDto(DateOnly Date, decimal Close);
}
