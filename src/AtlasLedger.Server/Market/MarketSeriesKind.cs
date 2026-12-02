// <copyright file="MarketSeriesKind.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    /// <summary>The kinds of series the market history store keeps (stored as numbers).</summary>
    public enum MarketSeriesKind
    {
        /// <summary>A ticker's daily closes.</summary>
        Closes = 0,

        /// <summary>A ticker's cash dividends.</summary>
        Dividends = 1,

        /// <summary>A ticker's splits.</summary>
        Splits = 2,

        /// <summary>A published interest rate (the risk-free rate).</summary>
        Rates = 3,
    }
}
