// <copyright file="IRankingStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Where the ledger keeps its rankings (the market database's <c>market.Ranking</c>, or memory when there is none): public
    /// data, once per server, read by every tenant.
    /// </summary>
    public interface IRankingStore
    {
        /// <summary>Keeps a ranking's leading companies, replacing anything kept for the same index and day.</summary>
        /// <param name="indexCode">The index ("TA500").</param>
        /// <param name="ranking">The ranking.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>When it is kept.</returns>
        Task SaveAsync(string indexCode, StoredRanking ranking, CancellationToken cancellationToken);

        /// <summary>Every ranking kept for an index, oldest first.</summary>
        /// <param name="indexCode">The index.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>The rankings.</returns>
        Task<IReadOnlyList<StoredRanking>> ReadAsync(string indexCode, CancellationToken cancellationToken);

        /// <summary>
        /// The indexes with at least one ranking kept, in order: what a personal index may be ranked by (founder, December
        /// 15: the page offers only rankings that exist).
        /// </summary>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>The index codes.</returns>
        Task<IReadOnlyList<string>> ReadIndexCodesAsync(CancellationToken cancellationToken);
    }
}
