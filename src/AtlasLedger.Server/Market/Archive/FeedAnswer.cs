// <copyright file="FeedAnswer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System.Collections.Generic;

    /// <summary>What the vendor answered to one request.</summary>
    /// <typeparam name="T">What the rows are.</typeparam>
    /// <param name="Rows">The rows, as the archive keeps them.</param>
    /// <param name="Calls">The API calls the vendor counts for the request.</param>
    /// <param name="Request">The path and query, without the token.</param>
    /// <param name="Found">False when the vendor has nothing for it (a 404).</param>
    public sealed record FeedAnswer<T>(IReadOnlyList<T> Rows, int Calls, string Request, bool Found = true);
}
