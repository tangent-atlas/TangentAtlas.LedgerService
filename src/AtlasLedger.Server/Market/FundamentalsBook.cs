// <copyright file="FundamentalsBook.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Concurrent;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Fundamentals held once for the server, like the rest of the vendor's public data: each security's asked for at most
    /// once a day, on the first holding page that wants it; not persisted, never part of a tenant.
    /// </summary>
    public sealed class FundamentalsBook
    {
        /// <summary>How long an answer serves before the vendor is asked again.</summary>
        public static readonly TimeSpan KeepFor = TimeSpan.FromDays(1);

        private readonly IFundamentalsSource source;

        private readonly TimeProvider clock;

        private readonly ConcurrentDictionary<string, (DateTimeOffset At, SecurityFundamentalsDto? Answer)> held = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Initializes a new instance of the <see cref="FundamentalsBook"/> class.
        /// </summary>
        /// <param name="source">The vendor.</param>
        /// <param name="clock">The clock.</param>
        public FundamentalsBook(IFundamentalsSource source, TimeProvider clock)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>A security's fundamentals: held, or from the vendor.</summary>
        /// <param name="ticker">Its ticker.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>Its fundamentals; null when the vendor has none.</returns>
        public async Task<SecurityFundamentalsDto?> GetAsync(string ticker, CancellationToken cancellationToken)
        {
            var now = this.clock.GetUtcNow();
            if (this.held.TryGetValue(ticker, out var kept) && now - kept.At < KeepFor)
            {
                return kept.Answer;
            }

            var answer = await this.source.GetAsync(ticker, cancellationToken).ConfigureAwait(false);
            this.held[ticker] = (now, answer);
            return answer;
        }
    }
}
