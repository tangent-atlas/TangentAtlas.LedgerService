// <copyright file="ArchivePeriod.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    /// <summary>The kind of period a share count is for (the schema's EodhdPeriod).</summary>
    public enum ArchivePeriod
    {
        /// <summary>A quarter.</summary>
        Quarterly = 1,

        /// <summary>A year.</summary>
        Annual = 2,
    }
}
