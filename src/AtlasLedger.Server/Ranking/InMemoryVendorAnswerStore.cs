// <copyright file="InMemoryVendorAnswerStore.cs" company="Tangent Atlas">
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

    /// <summary>The vendors' answers in memory (tests).</summary>
    public sealed class InMemoryVendorAnswerStore : IVendorAnswerStore
    {
        private readonly List<(string Source, string Request, DateTime FetchedAt, byte[] Body)> answers = [];

        /// <summary>Gets the number of answers kept.</summary>
        public int Count
        {
            get
            {
                lock (this.answers)
                {
                    return this.answers.Count;
                }
            }
        }

        /// <inheritdoc/>
        public Task<(DateTime FetchedAt, byte[] Body)?> LatestAsync(string source, string request, CancellationToken cancellationToken)
        {
            lock (this.answers)
            {
                var latest = this.answers.Where(row => row.Source == source && row.Request == request).OrderByDescending(row => row.FetchedAt).FirstOrDefault();
                return Task.FromResult(latest.Body is null ? null : ((DateTime FetchedAt, byte[] Body)?)(latest.FetchedAt, latest.Body));
            }
        }

        /// <inheritdoc/>
        public Task SaveAsync(string source, string request, DateTime fetchedAt, byte[] body, CancellationToken cancellationToken)
        {
            lock (this.answers)
            {
                this.answers.Add((source, request, fetchedAt, body));
            }

            return Task.CompletedTask;
        }
    }
}
