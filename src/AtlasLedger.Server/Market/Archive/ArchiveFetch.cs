// <copyright file="ArchiveFetch.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>One request to the vendor (eodhd.Fetch).</summary>
    /// <param name="Endpoint">The endpoint ("eod-bulk-last-day").</param>
    /// <param name="Request">The path and query, without the token.</param>
    /// <param name="FetchedAt">When it was fetched.</param>
    /// <param name="Day">The market day a bulk file covers; null for other requests.</param>
    /// <param name="Calls">The API calls EODHD counts for it.</param>
    /// <param name="Rows">The rows it returned.</param>
    /// <param name="Added">The rows it added to the archive.</param>
    /// <param name="Outcome">How it ended.</param>
    /// <param name="Message">Why it failed, if it did.</param>
    public sealed record ArchiveFetch(string Endpoint, string Request, DateTimeOffset FetchedAt, DateOnly? Day, int Calls, int Rows, int Added, ArchiveFetchOutcome Outcome, string? Message);
}
