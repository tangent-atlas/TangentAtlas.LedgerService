// <copyright file="ArchivedShareCount.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>Shares outstanding at a period's end (eodhd.ShareCount).</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Exchange">EODHD's exchange.</param>
    /// <param name="PeriodEnd">The period's last day.</param>
    /// <param name="Period">The kind of period.</param>
    /// <param name="Shares">The shares outstanding.</param>
    public sealed record ArchivedShareCount(string Code, string Exchange, DateOnly PeriodEnd, ArchivePeriod Period, decimal Shares);
}
