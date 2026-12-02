// <copyright file="MarketDividend.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>A cash dividend per share, to holders at the close before its ex-date.</summary>
    public sealed class MarketDividend
    {
        /// <summary>Gets or sets the ticker.</summary>
        public string Ticker { get; set; } = string.Empty;

        /// <summary>Gets or sets the ex-date.</summary>
        public DateOnly ExDate { get; set; }

        /// <summary>Gets or sets the payment date, when known.</summary>
        public DateOnly? PaymentDate { get; set; }

        /// <summary>Gets or sets the amount per share.</summary>
        public decimal Amount { get; set; }

        /// <summary>Gets or sets the currency (ISO 4217).</summary>
        public string Currency { get; set; } = string.Empty;
    }
}
