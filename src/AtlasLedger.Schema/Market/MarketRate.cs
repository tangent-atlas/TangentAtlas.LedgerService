// <copyright file="MarketRate.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>A published interest rate for a day, a fraction a year (the 13-week Treasury bill, TBILL-13W).</summary>
    public sealed class MarketRate
    {
        /// <summary>Gets or sets the rate's code.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets the day.</summary>
        public DateOnly Date { get; set; }

        /// <summary>Gets or sets the rate.</summary>
        public decimal Rate { get; set; }
    }
}
