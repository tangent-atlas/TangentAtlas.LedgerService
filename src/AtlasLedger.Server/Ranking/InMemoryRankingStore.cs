// <copyright file="InMemoryRankingStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>The rankings in memory: for a ledger without a database, and for tests.</summary>
    public sealed class InMemoryRankingStore : IRankingStore
    {
        private readonly Lock gate = new();
        private readonly Dictionary<(string Index, DateOnly Day), StoredRanking> rankings = [];

        /// <inheritdoc/>
        public Task SaveAsync(string indexCode, StoredRanking ranking, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ranking);
            lock (this.gate)
            {
                this.rankings[(indexCode, ranking.RankingDay)] = ranking;
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<StoredRanking>> ReadAsync(string indexCode, CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                IReadOnlyList<StoredRanking> found = [.. this.rankings.Where(pair => pair.Key.Index == indexCode).Select(pair => pair.Value).OrderBy(ranking => ranking.RankingDay)];
                return Task.FromResult(found);
            }
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<string>> ReadIndexCodesAsync(CancellationToken cancellationToken)
        {
            lock (this.gate)
            {
                IReadOnlyList<string> found = [.. this.rankings.Keys.Select(key => key.Index).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
                return Task.FromResult(found);
            }
        }
    }
}
