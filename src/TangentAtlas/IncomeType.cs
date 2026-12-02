// <copyright file="IncomeType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What kind of income.
    /// </summary>
    public enum IncomeType
    {
        /// <summary>A dividend.</summary>
        Dividend,

        /// <summary>Interest.</summary>
        Interest,

        /// <summary>A capital-gain distribution.</summary>
        CapitalGain,
    }
}
