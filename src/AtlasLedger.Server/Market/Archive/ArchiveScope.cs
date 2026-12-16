// <copyright file="ArchiveScope.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>
    /// What a fetch covered whole: anything kept within it that the fetch didn't return, EODHD no longer has, and the archive
    /// marks it removed (as a new row).  A listing's series over a range of days, or an exchange's whole symbol list.  A bulk
    /// day file is never a whole fetch: it misses listings now and then, and a missing bar there means nothing.
    /// </summary>
    /// <param name="Exchange">EODHD's exchange (empty for a rate).</param>
    /// <param name="Code">The listing (or rate); null for every listing on the exchange.</param>
    /// <param name="From">The first day covered; null for all.</param>
    /// <param name="Through">The last day covered; null for all.</param>
    public sealed record ArchiveScope(string Exchange, string? Code, DateOnly? From = null, DateOnly? Through = null);
}
