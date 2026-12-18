// <copyright file="ArchiveSeries.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    /// <summary>A listing's series, for the archive's coverage (eodhd.Coverage.Series; the schema's EodhdSeries).</summary>
    public enum ArchiveSeries
    {
        /// <summary>Its daily bars.</summary>
        DailyBars = 1,

        /// <summary>Its dividends.</summary>
        Dividends = 2,

        /// <summary>Its splits.</summary>
        Splits = 3,

        /// <summary>A rate's days.</summary>
        Rates = 4,

        /// <summary>A company's whole fundamentals answer: asked, whether the vendor had one or not.</summary>
        Fundamentals = 5,
    }
}
