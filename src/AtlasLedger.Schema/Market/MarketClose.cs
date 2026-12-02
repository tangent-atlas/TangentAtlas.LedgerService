// <copyright file="MarketClose.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>A ticker's official close on a market day, as traded that day (not adjusted).</summary>
    public sealed class MarketClose
    {
        /// <summary>Gets or sets the ticker (SPY).</summary>
        public string Ticker { get; set; } = string.Empty;

        /// <summary>Gets or sets the market day.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets the close, in US dollars.</summary>
        public decimal Close { get; set; }
    }
}
