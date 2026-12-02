// <copyright file="FutureType.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The kinds of future, by what underlies it.
    /// </summary>
    public enum FutureType
    {
        /// <summary>A single company's stock.</summary>
        Equity,

        /// <summary>A stock index.</summary>
        EquityIndex,

        /// <summary>An interest rate or a bond.</summary>
        InterestRate,

        /// <summary>A currency.</summary>
        Currency,

        /// <summary>A commodity.</summary>
        Commodity,
    }
}
