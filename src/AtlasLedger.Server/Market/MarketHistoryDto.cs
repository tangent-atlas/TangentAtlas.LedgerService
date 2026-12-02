// <copyright file="MarketHistoryDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Market history for a preview: the tickers asked for, from a day through the last close, and the risk-free rate; any
    /// ticker that couldn't be had is listed in Missing with why.
    /// </summary>
    public sealed record MarketHistoryDto(DateOnly From, DateOnly Through, IReadOnlyList<MarketTickerDto> Tickers, IReadOnlyList<MarketRateDto> RiskFreeRates, IReadOnlyDictionary<string, string> Missing);
}
