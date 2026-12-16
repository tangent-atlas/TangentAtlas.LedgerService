// <copyright file="ArchiveCoverage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>What has been asked of a listing's series (eodhd.Coverage).</summary>
    /// <param name="Series">The series.</param>
    /// <param name="Code">EODHD's code (or the rate's series).</param>
    /// <param name="Exchange">EODHD's exchange (empty for a rate).</param>
    /// <param name="From">The first day asked for.</param>
    /// <param name="Through">The last day asked for.</param>
    /// <param name="CheckedAt">When it was last asked for.</param>
    /// <param name="WholeAt">When the whole series was last asked for.</param>
    public sealed record ArchiveCoverage(ArchiveSeries Series, string Code, string Exchange, DateOnly From, DateOnly Through, DateTimeOffset CheckedAt, DateTimeOffset WholeAt);
}
