// <copyright file="RankingCommand.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Market;
    using Microsoft.Extensions.Configuration;

    /// <summary>
    /// The <c>rank</c> command: builds rankings from the vendor and prints them, to check the method against what is known
    /// (the forward test's rankings), and keeps them when asked.
    /// <list type="bullet">
    /// <item><c>rank</c>: the latest ranking day's top 25.</item>
    /// <item><c>rank --date 2026-09-11 --top 100</c>: one day's ranking (any day; the ranking days are the second Fridays).</item>
    /// <item><c>rank --since 2021</c>: every ranking day since, its top 10 on one line each.</item>
    /// <item><c>rank --since 2021 --audit true</c>: the same, then the corporate-action audit of every company that reached
    /// the top 150: each split, each jump in the share count, and the company's value every day (<see cref="CorporateActionAudit"/>).</item>
    /// <item><c>rank --since 2021 --edgar true</c>: the same, then the shares each ranking used for every company in its top
    /// 150 beside what the company told the SEC (<see cref="EdgarCheck"/>; SEC EDGAR, free, no key).</item>
    /// <item><c>--store true</c> with either: keep each ranking's top 150 in the ledger's database (<c>market.Ranking</c>),
    /// replacing what was kept for the same day; the portfolio page reads them (needs <c>--ConnectionStrings:Ledger</c>).</item>
    /// </list>
    /// The token is <c>MarketHistory__EodhdApiToken</c> or <c>EODHD_API_TOKEN</c> in the environment (tools\Show-Ranking.ps1
    /// sets it from the token kept for Start-LocalLedger.ps1).
    /// </summary>
    public static class RankingCommand
    {
        /// <summary>The command's name.</summary>
        public const string Name = "rank";

        /// <summary>The companies kept of each ranking: enough for the dial's 100 with restrictions and the next to fill.</summary>
        public const int Keep = 150;

        /// <summary>A ranking as kept: its leading companies.</summary>
        /// <param name="ranking">The ranking.</param>
        /// <returns>What is stored.</returns>
        public static StoredRanking ToStored(Ranking ranking)
        {
            ArgumentNullException.ThrowIfNull(ranking);
            return new StoredRanking(
                ranking.RankingDay,
                ranking.TradingDay,
                [.. ranking.Companies.Take(Keep).Select(company => new RankingEntry(company.Rank, company.Code, company.Cik, company.Name, company.Exchange, company.Value))]);
        }

        /// <summary>Runs the command.</summary>
        /// <param name="args">Its arguments.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>A task that completes when it has printed.</returns>
        public static async Task RunAsync(string[] args, CancellationToken cancellationToken)
        {
            try
            {
                await PrintAsync(args, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException or Microsoft.Data.SqlClient.SqlException)
            {
                Console.Error.WriteLine(exception.Message);
                Environment.ExitCode = 1;
            }
        }

        private static async Task PrintAsync(string[] args, CancellationToken cancellationToken)
        {
            var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
            var options = new MarketHistoryOptions
            {
                EodhdApiToken = configuration["MarketHistory:EodhdApiToken"] is { Length: > 0 } token ? token : configuration["EODHD_API_TOKEN"],
            };
            var top = int.Parse(configuration["top"] ?? "25", CultureInfo.InvariantCulture);
            using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
            var source = new EodhdRankingSource(httpClient, options)
            {
                Answers = configuration.GetConnectionString("Ledger") is { Length: > 0 } connection ? new SqlVendorAnswerStore(connection) : null,
                Fresh = string.Equals(configuration["fresh"], "true", StringComparison.OrdinalIgnoreCase),
            };
            var builder = new RankingBuilder(source);
            if (configuration["examine"] is { Length: > 0 } examine)
            {
                builder.Examine = int.Parse(examine, CultureInfo.InvariantCulture);
            }

            try
            {
                await PrintRankingsAsync(configuration, source, builder, top, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                var usage = source.Usage();
                Console.WriteLine();
                Console.WriteLine($"EODHD: {usage.Sum(row => row.Requests):N0} requests, {usage.Sum(row => row.Calls):N0} API calls ({string.Join(", ", usage.Select(row => $"{row.Endpoint} {row.Requests:N0}×{row.Calls / Math.Max(row.Requests, 1)}"))}); {source.FromStore:N0} answers from the store{(source.Answers is null ? " (none: no database given)" : string.Empty)}.");
            }
        }

        private static SqlRankingStore? StoreFor(IConfiguration configuration)
        {
            if (!string.Equals(configuration["store"], "true", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return configuration.GetConnectionString(AtlasLedger.Server.Persistence.PersistenceOptions.ConnectionName) is { Length: > 0 } connection
                ? new SqlRankingStore(connection)
                : throw new InvalidOperationException("--store true needs the ledger's database: pass --ConnectionStrings:Ledger (tools\\Show-Ranking.ps1 -Store does).");
        }

        private static async Task PrintRankingsAsync(IConfiguration configuration, EodhdRankingSource source, RankingBuilder builder, int top, CancellationToken cancellationToken)
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var store = StoreFor(configuration);
            if (configuration["since"] is { Length: > 0 } since)
            {
                var from = since.Length == 4 ? new DateOnly(int.Parse(since, CultureInfo.InvariantCulture), 1, 1) : DateOnly.Parse(since, CultureInfo.InvariantCulture);
                IReadOnlyCollection<string> kept = [];
                var ranked = new HashSet<string>(StringComparer.Ordinal);
                var used = new List<(DateOnly Day, RankedCompany Company)>();
                var auditTop = int.Parse(configuration["audit-top"] ?? "150", CultureInfo.InvariantCulture);
                foreach (var day in RankingRules.RankingDays(from, today))
                {
                    var ranking = await builder.BuildAsync(day, kept, cancellationToken).ConfigureAwait(false);
                    kept = [.. ranking.Companies.Select(company => company.Code)];
                    ranked.UnionWith(ranking.Companies.Take(auditTop).Select(company => company.Code));
                    used.AddRange(ranking.Companies.Take(auditTop).Select(company => (ranking.TradingDay, company)));
                    Console.WriteLine($"{ranking.TradingDay:yyyy-MM-dd}  {string.Join(' ', ranking.Companies.Take(Math.Min(top, 25)).Select(company => company.Code))}");
                    if (store is not null)
                    {
                        await store.SaveAsync(MarketRankingsController.TA500, ToStored(ranking), cancellationToken).ConfigureAwait(false);
                    }
                }

                if (store is not null)
                {
                    Console.WriteLine($"Kept in the ledger's database: the top {Keep} of each ranking.");
                }

                if (string.Equals(configuration["audit"], "true", StringComparison.OrdinalIgnoreCase))
                {
                    await PrintAuditAsync(builder, source, ranked, from, today, cancellationToken).ConfigureAwait(false);
                }

                if (string.Equals(configuration["edgar"], "true", StringComparison.OrdinalIgnoreCase))
                {
                    await PrintEdgarAsync(builder, used, cancellationToken).ConfigureAwait(false);
                }

                return;
            }

            var date = configuration["date"] is { Length: > 0 } text ? DateOnly.Parse(text, CultureInfo.InvariantCulture) : RankingRules.LatestRankingDay(today);
            var result = await builder.BuildAsync(date, cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"Ranking of {result.RankingDay:yyyy-MM-dd}, at the close of {result.TradingDay:yyyy-MM-dd}: {result.Examined} listings examined, {result.Companies.Count} companies kept.");
            foreach (var company in result.Companies.Take(top))
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{company.Rank,4}  {company.Code,-7} {Shorten(company.Name),-40} {company.Value / 1_000_000_000m,10:N1} bn   {company.Exchange}"));
            }

            if (result.Unknown.Count > 0)
            {
                Console.WriteLine($"No company data from the vendor for {result.Unknown.Count}: {string.Join(' ', result.Unknown.Take(40))}");
            }

            if (store is not null)
            {
                await store.SaveAsync(MarketRankingsController.TA500, ToStored(result), cancellationToken).ConfigureAwait(false);
                Console.WriteLine($"Kept in the ledger's database: its top {Keep}.");
            }
        }

        /// <summary>
        /// The corporate-action audit of every company that reached the top places in any ranking printed: each split
        /// checked against the closes and the value, each unexplained jump in the share count named.
        /// </summary>
        private static async Task PrintAuditAsync(RankingBuilder builder, EodhdRankingSource source, HashSet<string> ranked, DateOnly from, DateOnly to, CancellationToken cancellationToken)
        {
            var companies = builder.Companies.Where(company => ranked.Contains(company.Code)).OrderBy(company => company.Code, StringComparer.Ordinal).ToList();
            var splits = companies.SelectMany(company => company.Splits.Where(split => split.Date >= from)).ToList();
            var findings = companies.SelectMany(company => CorporateActionAudit.Audit(company, from)).ToList();
            foreach (var company in companies)
            {
                var closes = await source.GetClosesAsync(company.Code, from, to, cancellationToken).ConfigureAwait(false);
                findings.AddRange(CorporateActionAudit.AuditValues(company, closes));
            }

            Console.WriteLine();
            Console.WriteLine($"Corporate actions since {from:yyyy-MM-dd}: {companies.Count} companies, {splits.Count} splits ({splits.Count(split => split.IsConfirmed)} borne out by the closes), {findings.Count} findings.");
            foreach (var company in companies.Where(company => company.Splits.Any(split => split.Date >= from)))
            {
                foreach (var split in company.Splits.Where(split => split.Date >= from))
                {
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {company.Code,-6} {split.Date:yyyy-MM-dd} {split.Ratio,8:0.####}   price moved {split.PriceRatio,8:0.####}×   confirmed {split.IsConfirmed,-5}   restated {company.IsRestatedFor(split)}"));
                }
            }

            foreach (var finding in findings)
            {
                Console.WriteLine($"  ! {finding}");
            }
        }

        /// <summary>
        /// The shares each ranking used beside the SEC's cover counts: a line for each company that differs by more than
        /// <see cref="EdgarCheck.Tolerance"/> on any ranking day (marked "≠"), and a count of those EDGAR can't check.
        /// </summary>
        private static async Task PrintEdgarAsync(RankingBuilder builder, List<(DateOnly Day, RankedCompany Company)> used, CancellationToken cancellationToken)
        {
            var facts = builder.Companies.ToDictionary(company => company.Code, StringComparer.Ordinal);
            using var httpClient = EdgarSharesSource.CreateHttpClient();
            var edgar = new EdgarSharesSource(httpClient);
            var comparisons = new List<EdgarComparison>();
            var noCik = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var company in used.GroupBy(row => row.Company.Cik, StringComparer.Ordinal))
            {
                if (company.Key.Length == 0)
                {
                    noCik.UnionWith(company.Select(row => row.Company.Code));
                    continue;
                }

                IReadOnlyList<EdgarCoverCount> counts;
                try
                {
                    counts = await edgar.GetCountsAsync(company.Key, company.Min(row => row.Day).AddDays(-EdgarCheck.Recent), cancellationToken).ConfigureAwait(false);
                }
                catch (HttpRequestException exception)
                {
                    Console.WriteLine($"  EDGAR didn't answer for CIK {company.Key} ({company.First().Company.Code}): {exception.Message}");
                    continue;
                }

                comparisons.AddRange(company.Select(row => EdgarCheck.Compare(
                    row.Company.Code,
                    row.Day,
                    row.Company.Shares,
                    counts,
                    facts.TryGetValue(row.Company.Code, out var listing) ? listing.Splits : [])));
            }

            var checkedRows = comparisons.Where(row => row.Edgar is not null).ToList();
            Console.WriteLine();
            Console.WriteLine($"SEC EDGAR: {used.Select(row => row.Company.Cik).Distinct(StringComparer.Ordinal).Count():N0} companies, {edgar.Requests:N0} requests; {checkedRows.Count:N0} company-days compared, {checkedRows.Count(row => row.Agrees):N0} within {EdgarCheck.Tolerance:P0}, {checkedRows.Count(row => !row.Agrees):N0} not; {comparisons.Count - checkedRows.Count:N0} with no SEC count within {EdgarCheck.Recent} days{(noCik.Count > 0 ? $"; no CIK: {string.Join(' ', noCik)}" : string.Empty)}.");
            foreach (var company in checkedRows.Where(row => !row.Agrees).GroupBy(row => row.Code, StringComparer.Ordinal).OrderByDescending(group => group.Max(row => Math.Abs(row.Gap!.Value))))
            {
                var worst = company.OrderByDescending(row => Math.Abs(row.Gap!.Value)).First();
                var days = checkedRows.Count(row => row.Code == company.Key);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  ≠ {company.Key,-6} {company.Count(),2} of {days,2} days ({string.Join(' ', company.Select(row => row.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))}); largest {worst.Gap,7:+0.0%;-0.0%} on {worst.Day:yyyy-MM-dd}: ours {worst.Ours / 1_000_000m:N1}m, SEC {worst.Edgar / 1_000_000m:N1}m as of {worst.AsOf:yyyy-MM-dd} ({worst.Form})"));
            }

            var uncheckable = comparisons.Where(row => row.Edgar is null).Select(row => row.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            if (uncheckable.Count > 0)
            {
                Console.WriteLine($"  No SEC count for some days: {string.Join(' ', uncheckable)}");
            }
        }

        private static string Shorten(string name) => name.Length <= 40 ? name : name[..39] + "…";
    }
}
