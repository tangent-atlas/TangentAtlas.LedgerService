// <copyright file="EodhdSeries.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    /// <summary>A listing's series, for the archive's coverage.  Stored as its number.</summary>
    public enum EodhdSeries
    {
        /// <summary>Its daily bars.</summary>
        DailyBars = 1,

        /// <summary>Its dividends.</summary>
        Dividends = 2,

        /// <summary>Its splits.</summary>
        Splits = 3,

        /// <summary>A rate's days (the Treasury's).</summary>
        Rates = 4,
    }
}
