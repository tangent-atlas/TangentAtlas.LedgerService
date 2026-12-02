// <copyright file="MarketRanking.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;

    /// <summary>
    /// One company's place in an index's ranking on a ranking day (TA500: the second Friday of March, June, September and
    /// December), as the ledger built it from the vendor's data.  Derived from public data licensed to Tangent Atlas, the
    /// same for every tenant, so no <c>TenantId</c>.  Kept because a ranking is a fact of its day: built once, never
    /// rebuilt from later data.
    /// </summary>
    public sealed class MarketRanking
    {
        /// <summary>Gets or sets the index ("TA500").</summary>
        public string IndexCode { get; set; } = string.Empty;

        /// <summary>Gets or sets the ranking day.</summary>
        public DateOnly RankingDay { get; set; }

        /// <summary>Gets or sets the company's place, from 1.</summary>
        public int Rank { get; set; }

        /// <summary>Gets or sets the day whose closes it was ranked at (the ranking day, or the trading day before it).</summary>
        public DateOnly TradingDay { get; set; }

        /// <summary>Gets or sets the listing it is held through (its most traded class), as the vendor names it.</summary>
        public string Code { get; set; } = string.Empty;

        /// <summary>Gets or sets the company's SEC CIK.</summary>
        public string Cik { get; set; } = string.Empty;

        /// <summary>Gets or sets the company's name.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Gets or sets the listing's exchange.</summary>
        public string Exchange { get; set; } = string.Empty;

        /// <summary>Gets or sets the company's full market value that day, in dollars.</summary>
        public decimal MarketValue { get; set; }
    }
}
