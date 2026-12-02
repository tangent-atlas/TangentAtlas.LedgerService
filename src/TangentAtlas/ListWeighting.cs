// <copyright file="ListWeighting.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// How a custom list's companies are weighted.  Stored as a number: never renumber.
    /// </summary>
    public enum ListWeighting
    {
        /// <summary>Each the same.</summary>
        Equal = 0,

        /// <summary>By full market value.</summary>
        MarketValue = 1,

        /// <summary>By the fractions the customer gives.</summary>
        Fixed = 2,
    }
}
