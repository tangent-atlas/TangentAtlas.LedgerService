// <copyright file="RankingBuilder.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Builds a ranking for any day from the vendor, the same way for history and for each new quarter.
    /// <list type="bullet">
    /// <item>Who traded that day: the vendor's file of the whole market for that day, which holds companies since
    /// delisted, so history has no survivor bias.</item>
    /// <item>The pool: common stock on the NYSE and Nasdaq (by the vendor's symbol lists), the most traded by value first, and every company the last ranking kept.</item>
    /// <item>Each listing's company data and share counts: asked once and kept, so every ranking day reuses them.</item>
    /// <item>The ranking: <see cref="RankingRules.Rank"/>, at that day's close.</item>
    /// </list>
    /// </summary>
    public sealed class RankingBuilder
    {
        /// <summary>The most days back from a ranking day to find a close (a holiday or a closure).</summary>
        private const int MaximumDaysBack = 7;

        private readonly IRankingSource source;

        private readonly ConcurrentDictionary<string, Task<CompanyFacts?>> companies = new(StringComparer.Ordinal);

        private IReadOnlyDictionary<string, VendorSymbol>? symbols;

        /// <summary>
        /// Initializes a new instance of the <see cref="RankingBuilder"/> class.
        /// </summary>
        /// <param name="source">Where the inputs come from.</param>
        public RankingBuilder(IRankingSource source)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
        }

        /// <summary>Gets or sets how many listings are examined each day, by value traded: well past the largest companies.</summary>
        public int Examine { get; set; } = 1000;

        /// <summary>Gets the company data asked for so far, by listing (for the audit).</summary>
        public IEnumerable<CompanyFacts> Companies => this.companies.Values.Where(task => task.IsCompletedSuccessfully && task.Result is not null).Select(task => task.Result!);

        /// <summary>Gets or sets how many companies a ranking keeps.</summary>
        public int Keep { get; set; } = 300;

        /// <summary>Gets or sets how many requests for company data run at once.</summary>
        public int Parallelism { get; set; } = 8;

        /// <summary>Builds the ranking for a day, at its close or the last close before it.</summary>
        /// <param name="rankingDay">The ranking day.</param>
        /// <param name="cancellationToken">Cancels the build.</param>
        /// <returns>The ranking.</returns>
        public Task<Ranking> BuildAsync(DateOnly rankingDay, CancellationToken cancellationToken) => this.BuildAsync(rankingDay, [], cancellationToken);

        /// <summary>
        /// Builds the ranking for a day, at its close or the last close before it, examining as well the listings named
        /// (the companies the last ranking kept): the vendor restates past volume for later splits, so a company that later
        /// reverse-splits shows too little value traded in history, and must not drop out of the pool for that.
        /// </summary>
        /// <param name="rankingDay">The ranking day.</param>
        /// <param name="alsoExamine">Listings examined whatever their value traded.</param>
        /// <param name="cancellationToken">Cancels the build.</param>
        /// <returns>The ranking.</returns>
        public async Task<Ranking> BuildAsync(DateOnly rankingDay, IReadOnlyCollection<string> alsoExamine, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(alsoExamine);
            var (tradingDay, bars) = await this.LastCloseAsync(rankingDay, cancellationToken).ConfigureAwait(false);
            this.symbols ??= await this.source.GetSymbolsAsync(cancellationToken).ConfigureAwait(false);
            var pool = bars
                .Where(bar => bar.Close > 0m && bar.Volume > 0m && this.MayBeRanked(bar.Code))
                .OrderByDescending(bar => bar.Close * bar.Volume)
                .ThenBy(bar => bar.Code, StringComparer.Ordinal)
                .Take(this.Examine)
                .ToList();
            var examined = pool.Select(bar => bar.Code).ToHashSet(StringComparer.Ordinal);
            pool.AddRange(bars.Where(bar => bar.Close > 0m && alsoExamine.Contains(bar.Code) && !examined.Contains(bar.Code)));

            var facts = new CompanyFacts?[pool.Count];
            await Parallel.ForAsync(0, pool.Count, new ParallelOptions { MaxDegreeOfParallelism = this.Parallelism, CancellationToken = cancellationToken }, async (index, token) =>
                facts[index] = await this.CompanyAsync(pool[index].Code, token).ConfigureAwait(false)).ConfigureAwait(false);

            var seasoning = RankingRules.SeasoningDate(tradingDay);
            var candidates = new List<RankingCandidate>();
            var unknown = new List<string>();
            for (var index = 0; index < pool.Count; index++)
            {
                var bar = pool[index];
                if (facts[index] is not { } company)
                {
                    unknown.Add(bar.Code);
                    continue;
                }

                var exchange = company.Exchange.Length > 0 ? company.Exchange : this.symbols.GetValueOrDefault(bar.Code)?.Exchange ?? string.Empty;
                candidates.Add(new RankingCandidate(
                    bar.Code,
                    company.Cik,
                    company.Name,
                    company.SecurityType,
                    RankingCorrections.CountryOn(bar.Code, company.Country, tradingDay),
                    exchange,
                    bar.Close,
                    bar.Volume,
                    RankingRules.InClassUnits(bar.Code, company.SharesOn(tradingDay)),
                    company.FirstClose is { } first && first <= seasoning));
            }

            return new Ranking(rankingDay, tradingDay, RankingRules.Rank(candidates, this.Keep), pool.Count, unknown);
        }

        private static async Task<CompanyFacts?> CorrectedAsync(Task<CompanyFacts?> company) =>
            await company.ConfigureAwait(false) is { } facts ? RankingCorrections.Apply(facts) : null;

        /// <summary>
        /// Whether a listing could be ranked, by the vendor's symbol lists: common stock on the NYSE or Nasdaq.  A delisted
        /// symbol is judged by its type only (its exchange may no longer be named); one in neither list is examined.
        /// </summary>
        private bool MayBeRanked(string code)
        {
            if (this.symbols?.GetValueOrDefault(code) is not { } symbol)
            {
                return true;
            }

            return string.Equals(symbol.Type, "Common Stock", StringComparison.OrdinalIgnoreCase) && (symbol.IsDelisted || RankingRules.Exchanges.Contains(symbol.Exchange));
        }

        private Task<CompanyFacts?> CompanyAsync(string code, CancellationToken cancellationToken) =>
            this.companies.GetOrAdd(code, key => CorrectedAsync(this.source.GetCompanyAsync(key, cancellationToken)));

        private async Task<(DateOnly Day, IReadOnlyList<DailyBar> Bars)> LastCloseAsync(DateOnly rankingDay, CancellationToken cancellationToken)
        {
            for (var back = 0; back <= MaximumDaysBack; back++)
            {
                var day = rankingDay.AddDays(-back);
                var bars = await this.source.GetDayAsync(day, cancellationToken).ConfigureAwait(false);
                if (bars.Count > 0)
                {
                    return (day, bars);
                }
            }

            throw new InvalidOperationException($"No close in the {MaximumDaysBack} days to {rankingDay:yyyy-MM-dd}.");
        }
    }
}
