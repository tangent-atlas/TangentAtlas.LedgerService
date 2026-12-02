// <copyright file="MarketSplit.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>A split effective at the open of its date: each share becomes Ratio shares.</summary>
    public sealed class MarketSplit
    {
        /// <summary>Gets or sets the ticker.</summary>
        public string Ticker { get; set; } = string.Empty;

        /// <summary>Gets or sets the date.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets the ratio (2 for 2-for-1).</summary>
        public decimal Ratio { get; set; }
    }
}
