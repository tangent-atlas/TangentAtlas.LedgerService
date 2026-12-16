// <copyright file="EodhdPeriod.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    /// <summary>The kind of period a share count is for.  Stored as its number.</summary>
    public enum EodhdPeriod
    {
        /// <summary>A quarter (EODHD's "quarterly").</summary>
        Quarterly = 1,

        /// <summary>A year (EODHD's "annual").</summary>
        Annual = 2,
    }
}
