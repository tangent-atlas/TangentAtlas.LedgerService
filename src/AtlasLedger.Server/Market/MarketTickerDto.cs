// <copyright file="MarketTickerDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System.Collections.Generic;

    /// <summary>One ticker's history.</summary>
    public sealed record MarketTickerDto(string Ticker, IReadOnlyList<MarketCloseDto> Closes, IReadOnlyList<MarketDividendDto> Dividends, IReadOnlyList<MarketSplitDto> Splits);
}
