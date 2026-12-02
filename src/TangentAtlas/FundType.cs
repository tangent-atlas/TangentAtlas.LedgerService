// <copyright file="FundType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of fund.
    /// </summary>
    public enum FundType
    {
        /// <summary>An exchange-traded fund.</summary>
        ExchangeTradedFund,

        /// <summary>A mutual fund, bought and sold at its daily net asset value.</summary>
        MutualFund,

        /// <summary>A money market fund, held as a cash equivalent.</summary>
        MoneyMarketFund,

        /// <summary>A closed-end fund, traded on an exchange with a fixed number of shares.</summary>
        ClosedEndFund,
    }
}
