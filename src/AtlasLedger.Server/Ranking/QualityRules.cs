// <copyright file="QualityRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System.Collections.Generic;

    /// <summary>
    /// The quality ranking's rules (TA500Q): the most profitable of the largest US companies, by the SEC filings each had made
    /// by the ranking day.  A port of the forward test's <c>forward/quality.py</c> (PREREGISTRATION-JOE100Q.md, the Joe 100
    /// by Quality at 18%), which must change with it, as a new model:
    /// <list type="bullet">
    /// <item><b>The universe:</b> the <see cref="Universe"/> largest companies of the market-value ranking (TA500) on the day.</item>
    /// <item><b>Profitability</b> (Novy-Marx, 2013), from the SEC's XBRL company facts filed on or before the day, each fiscal
    /// year as first reported: gross profit ÷ total assets from 10-K filings for a full fiscal year; a company that has never
    /// reported a gross profit or a cost of revenue (banks, insurers) by net income ÷ total assets (return on assets).  The
    /// latest fiscal year known is used, if it ended within <see cref="FreshDays"/> days.</item>
    /// <item><b>The rank:</b> each company's percentile within its own group, most profitable first; ties by the measure
    /// itself, then by market value.</item>
    /// </list>
    /// </summary>
    public static class QualityRules
    {
        /// <summary>The index ranked by quality.</summary>
        public const string IndexCode = "TA500Q";

        /// <summary>The largest companies of the market-value ranking examined.</summary>
        public const int Universe = 200;

        /// <summary>The most profitable of them held by the Joe 100 by Quality at 18%.</summary>
        public const int Size = 100;

        /// <summary>The latest fiscal year must have ended within this many days of the ranking day.</summary>
        public const int FreshDays = 550;

        /// <summary>The shortest period read as a full fiscal year, in days.</summary>
        public const int YearDaysLeast = 350;

        /// <summary>The longest period read as a full fiscal year, in days.</summary>
        public const int YearDaysMost = 380;

        /// <summary>The kind of a company measured by gross profit ÷ total assets.</summary>
        public const string GrossProfitability = "gpa";

        /// <summary>The kind of a company measured by net income ÷ total assets.</summary>
        public const string ReturnOnAssets = "roa";

        /// <summary>Gets the revenue tags, in order (the first wins a tie).</summary>
        public static IReadOnlyList<string> Revenue { get; } =
        [
            "Revenues", "RevenueFromContractWithCustomerExcludingAssessedTax", "SalesRevenueNet",
            "RevenueFromContractWithCustomerIncludingAssessedTax", "SalesRevenueGoodsNet",
        ];

        /// <summary>Gets the net income tags, in order.</summary>
        public static IReadOnlyList<string> NetIncome { get; } = ["NetIncomeLoss", "ProfitLoss", "NetIncomeLossAvailableToCommonStockholdersBasic"];

        /// <summary>Gets the cost of revenue tags, in order.</summary>
        public static IReadOnlyList<string> Cost { get; } =
        [
            "CostOfRevenue", "CostOfGoodsAndServicesSold", "CostOfGoodsSold",
            "CostOfGoodsAndServiceExcludingDepreciationDepletionAndAmortization",
        ];
    }
}
