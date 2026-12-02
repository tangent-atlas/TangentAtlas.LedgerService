// <copyright file="MarketRateDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>A rate a year, by day.</summary>
    public sealed record MarketRateDto(DateOnly Date, decimal Rate);
}
