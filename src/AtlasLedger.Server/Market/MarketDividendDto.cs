// <copyright file="MarketDividendDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>A cash dividend per share, by ex-date.</summary>
    public sealed record MarketDividendDto(DateOnly ExDate, decimal Amount);
}
