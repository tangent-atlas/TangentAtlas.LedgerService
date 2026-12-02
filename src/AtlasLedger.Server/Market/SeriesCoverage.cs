// <copyright file="SeriesCoverage.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// What has been fetched of a series: every day from From through Through has been asked of the vendor and what it had
    /// is stored.  FetchedAt is the last fetch; VerifiedAt the last time the whole series was fetched again (to catch the
    /// vendor's corrections).
    /// </summary>
    public sealed record SeriesCoverage(DateOnly From, DateOnly Through, DateTimeOffset FetchedAt, DateTimeOffset VerifiedAt);
}
