// <copyright file="IVendorAnswerStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// A market-data vendor's answers as they came (<c>market.VendorAnswer</c>): read before asking the vendor, written after.
    /// </summary>
    public interface IVendorAnswerStore
    {
        /// <summary>The latest answer kept for a request.</summary>
        /// <param name="source">The vendor ("EODHD").</param>
        /// <param name="request">The path and query, without the token.</param>
        /// <param name="cancellationToken">Cancels the read.</param>
        /// <returns>When it was fetched and its body (as it came, uncompressed), or null if none is kept.</returns>
        Task<(DateTime FetchedAt, byte[] Body)?> LatestAsync(string source, string request, CancellationToken cancellationToken);

        /// <summary>Keeps an answer.</summary>
        /// <param name="source">The vendor.</param>
        /// <param name="request">The path and query, without the token.</param>
        /// <param name="fetchedAt">When it was fetched (UTC).</param>
        /// <param name="body">The body as it came.</param>
        /// <param name="cancellationToken">Cancels the write.</param>
        /// <returns>A task.</returns>
        Task SaveAsync(string source, string request, DateTime fetchedAt, byte[] body, CancellationToken cancellationToken);
    }
}
