// <copyright file="ArchivedFundamentals.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>A company's fundamentals answer as it came (eodhd.Fundamentals).</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Exchange">EODHD's exchange.</param>
    /// <param name="Sections">The sections asked for.</param>
    /// <param name="FetchedAt">When it was fetched (UTC).</param>
    /// <param name="Body">The answer as it came.</param>
    public sealed record ArchivedFundamentals(string Code, string Exchange, string Sections, DateTimeOffset FetchedAt, byte[] Body);
}
