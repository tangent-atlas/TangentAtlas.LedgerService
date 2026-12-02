// <copyright file="FixedIncomeType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of fixed income.
    /// </summary>
    public enum FixedIncomeType
    {
        /// <summary>A bond that pays no interest until maturity, sold at a discount (a Treasury bill, say).</summary>
        ZeroCoupon,

        /// <summary>A bond that pays interest at a fixed rate.</summary>
        Coupon,

        /// <summary>A bond whose interest rate is reset from a reference rate.</summary>
        FloatingRate,

        /// <summary>A bond backed by a pool of mortgages.</summary>
        MortgageBacked,

        /// <summary>A bond backed by a pool of other loans or receivables.</summary>
        AssetBacked,

        /// <summary>A bond that can be exchanged for the issuer's stock.</summary>
        Convertible,
    }
}
