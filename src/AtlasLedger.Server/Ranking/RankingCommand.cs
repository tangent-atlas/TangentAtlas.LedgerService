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
    using AtlasLedger.Model;
    using AtlasLedger.Server.Market;
    using AtlasLedger.Server.Market.Archive;
    using Microsoft.Extensions.Configuration;

    /// <summary>
    /// The <c>rank</c> command: builds rankings and prints them, to check the method against what is known (the forward
    /// test's rankings), and keeps them when asked.  Every input is read from the market archive
    /// (<see cref="ArchiveRankingSource"/>); what it lacks is fetched into it first, within <c>--budget</c> (default
    /// 60,000 calls), so a ranking run again reads exactly what it read the first time.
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
    /// <item><c>--quality true</c> with either: also rank each day's 200 largest by profitability (TA500Q,
    /// <see cref="QualityRules"/>) from the SEC's company facts, kept with EODHD's answers (source SEC); with
    /// <c>--store true</c> its top 150 are kept too, under TA500Q.</item>
    /// <item><c>--offline true</c>: read only what the archive keeps and never ask EODHD (an input not kept stops the run and
    /// is named): a past day ranked again at no cost in API calls.  No token is needed.  The SEC, which is free, is
    /// still asked for company facts not kept; <c>--sec-offline true</c> reads only kept ones too.</item>
    /// <item><c>--source vendor</c>: ask EODHD directly instead, its answers kept in <c>market.VendorAnswer</c> (the way
    /// rankings were built before the archive; <c>--fresh true</c> asks again for answers kept).</item>
    /// <item><c>--answers FOLDER</c> (the vendor asked directly, as <c>--source vendor</c>) and <c>--sec-answers FOLDER</c>: read (and keep) the answers in folders in the forward
    /// test's format (<see cref="FolderVendorAnswerStore"/>) instead of the database: the forward test's own answers for a
    /// day, for the parity check.</item>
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

        /// <summary>The EODHD calls a run may spend fetching what the archive lacks, unless <c>--budget</c> says otherwise.</summary>
        public const int DefaultBudget = 60_000;

        /// <summary>The first day of each company's bars the archive is filled from (the market archive's own default).</summary>
        public static readonly DateOnly HistoryFrom = new(2019, 1, 1);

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

        /// <summary>The quality ranking of a market-value ranking (TA500Q): its 200 largest by profitability.</summary>
        /// <param name="ranking">The market-value ranking.</param>
        /// <param name="sec">The SEC's company facts.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>Every company that could be measured, the most profitable first.</returns>
        public static async Task<IReadOnlyList<QualityRankedCompany>> RankByQualityAsync(Ranking ranking, SecCompanyFactsSource sec, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ranking);
            ArgumentNullException.ThrowIfNull(sec);
            var profitability = new Dictionary<string, Profitability?>(StringComparer.Ordinal);
            foreach (var company in ranking.Companies.Take(QualityRules.Universe).Where(company => company.Cik.Length > 0))
            {
                profitability[company.Cik] = await sec.GetAsync(company.Cik, ranking.RankingDay, cancellationToken).ConfigureAwait(false);
            }

            return QualityRanking.Rank(ranking.Companies, profitability, ranking.TradingDay);
        }

        /// <summary>A quality ranking as kept: its leading companies, each with its market value, under TA500Q.</summary>
        /// <param name="ranking">The market-value ranking it was drawn from.</param>
        /// <param name="quality">The quality ranking.</param>
        /// <returns>What is stored.</returns>
        public static StoredRanking ToStored(Ranking ranking, IReadOnlyList<QualityRankedCompany> quality)
        {
            ArgumentNullException.ThrowIfNull(ranking);
            ArgumentNullException.ThrowIfNull(quality);
            return new StoredRanking(
                ranking.RankingDay,
                ranking.TradingDay,
                [.. quality.Take(Keep).Select(row => new RankingEntry(row.Rank, row.Company.Code, row.Company.Cik, row.Company.Name, row.Company.Exchange, row.Company.Value))]);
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
            using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(180) };
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
            var connectionString = configuration.GetConnectionString("Ledger");
            var database = connectionString is { Length: > 0 } connection ? new SqlVendorAnswerStore(connection) : null;
            var offline = IsOn(configuration, "offline");
            var useVendor = string.Equals(configuration["source"], "vendor", StringComparison.OrdinalIgnoreCase) || configuration["answers"] is { Length: > 0 };
            EodhdRankingSource? vendor = null;
            ArchiveWriter? writer = null;
            IRankingSource source;
            if (useVendor)
            {
                // The vendor asked directly, its answers kept in market.VendorAnswer or a folder: the forward test's parity
                // check reads its own answers this way.
                vendor = new EodhdRankingSource(httpClient, options)
                {
                    Answers = configuration["answers"] is { Length: > 0 } folder ? new FolderVendorAnswerStore(folder, EodhdRankingSource.StoreSource) : database,
                    Fresh = IsOn(configuration, "fresh"),
                    Offline = offline,
                };
                source = vendor;
            }
            else
            {
                // The market archive: every input read from it, what it lacks fetched into it first (none offline).
                if (connectionString is not { Length: > 0 })
                {
                    throw new InvalidOperationException("The ranking reads the market archive in the ledger's database: pass --ConnectionStrings:Ledger (tools\\Show-Ranking.ps1 does), or --source vendor.");
                }

                var archive = new SqlMarketArchive(connectionString);
                if (!offline)
                {
                    if (string.IsNullOrEmpty(options.EodhdApiToken))
                    {
                        throw new InvalidOperationException("No EODHD token to fetch what the archive lacks: set EODHD_API_TOKEN (tools\\Show-Ranking.ps1 does), or rank with --offline true from what it keeps.");
                    }

                    var budget = new CallBudget(int.Parse(configuration["budget"] ?? DefaultBudget.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));
                    writer = new ArchiveWriter(archive, new EodhdArchiveFeed(httpClient, options), budget);
                }

                var days = RankingDaysOf(configuration, DateOnly.FromDateTime(DateTime.Today));
                var latest = MarketCalendar.LatestClosedDay(DateTimeOffset.UtcNow, new MarketHistoryOptions().ClosesPublishedAfter);
                var historyFrom = RankingRules.SeasoningDate(days[0]) < HistoryFrom ? RankingRules.SeasoningDate(days[0]) : HistoryFrom;
                source = new ArchiveRankingSource(archive, writer, historyFrom, days[^1], latest);
            }

            using var secClient = EdgarSharesSource.CreateHttpClient();
            var quality = IsOn(configuration, "quality")
                ? new SecCompanyFactsSource(secClient)
                {
                    Answers = configuration["sec-answers"] is { Length: > 0 } secFolder ? new FolderVendorAnswerStore(secFolder, SecCompanyFactsSource.StoreSource) : database,
                    Offline = IsOn(configuration, "sec-offline"),
                }
                : null;
            var builder = new RankingBuilder(source);
            if (configuration["examine"] is { Length: > 0 } examine)
            {
                builder.Examine = int.Parse(examine, CultureInfo.InvariantCulture);
            }

            try
            {
                await PrintRankingsAsync(configuration, source, builder, quality, top, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Console.WriteLine();
                if (vendor is not null)
                {
                    var usage = vendor.Usage();
                    Console.WriteLine($"EODHD: {usage.Sum(row => row.Requests):N0} requests, {usage.Sum(row => row.Calls):N0} API calls ({string.Join(", ", usage.Select(row => $"{row.Endpoint} {row.Requests:N0}×{row.Calls / Math.Max(row.Requests, 1)}"))}); {vendor.FromStore:N0} answers from the store{(vendor.Answers is null ? " (none: no database given)" : string.Empty)}.");
                }
                else if (writer is not null)
                {
                    var usage = writer.Usage();
                    Console.WriteLine($"Read from the market archive.  Fetched into it from EODHD: {usage.Sum(row => row.Requests):N0} requests, {usage.Sum(row => row.Calls):N0} API calls of a budget of {writer.Budget.Limit:N0}{(usage.Count > 0 ? $" ({string.Join(", ", usage.Select(row => $"{row.Endpoint} {row.Requests:N0}"))})" : string.Empty)}.");
                }
                else
                {
                    Console.WriteLine("Read from the market archive only (--offline): no EODHD calls.");
                }

                if (quality is not null)
                {
                    Console.WriteLine($"SEC: {quality.Requests:N0} requests; {quality.FromStore:N0} answers from the store.");
                }
            }
        }

        /// <summary>The ranking days a run covers: every one since <c>--since</c>, or the one day asked for (the latest by default).</summary>
        private static IReadOnlyList<DateOnly> RankingDaysOf(IConfiguration configuration, DateOnly today)
        {
            if (configuration["since"] is { Length: > 0 } since)
            {
                var from = since.Length == 4 ? new DateOnly(int.Parse(since, CultureInfo.InvariantCulture), 1, 1) : DateOnly.Parse(since, CultureInfo.InvariantCulture);
                var days = RankingRules.RankingDays(from, today).ToList();
                if (days.Count > 0)
                {
                    return days;
                }
            }

            return [configuration["date"] is { Length: > 0 } text ? DateOnly.Parse(text, CultureInfo.InvariantCulture) : RankingRules.LatestRankingDay(today)];
        }

        private static bool IsOn(IConfiguration configuration, string name) => string.Equals(configuration[name], "true", StringComparison.OrdinalIgnoreCase);

        private static SqlRankingStore? StoreFor(IConfiguration configuration)
        {
            if (!IsOn(configuration, "store"))
            {
                return null;
            }

            return configuration.GetConnectionString(AtlasLedger.Server.Persistence.PersistenceOptions.ConnectionName) is { Length: > 0 } connection
                ? new SqlRankingStore(connection)
                : throw new InvalidOperationException("--store true needs the ledger's database: pass --ConnectionStrings:Ledger (tools\\Show-Ranking.ps1 -Store does).");
        }

        private static async Task PrintRankingsAsync(IConfiguration configuration, IRankingSource source, RankingBuilder builder, SecCompanyFactsSource? quality, int top, CancellationToken cancellationToken)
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

                    if (quality is not null)
                    {
                        var byQuality = await RankByQualityAsync(ranking, quality, cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"{ranking.TradingDay:yyyy-MM-dd}  {QualityRules.IndexCode}: {string.Join(' ', byQuality.Take(Math.Min(top, 25)).Select(row => row.Company.Code))}");
                        if (store is not null)
                        {
                            await store.SaveAsync(QualityRules.IndexCode, ToStored(ranking, byQuality), cancellationToken).ConfigureAwait(false);
                        }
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

            if (quality is not null)
            {
                await PrintQualityAsync(configuration, result, quality, store, top, cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// A day's quality ranking (TA500Q), printed; kept with <c>--store true</c>; and with <c>--csv FILE</c> written in full,
        /// one line per company ranked, for the comparison with the forward test's (<c>forward/quality.py</c>).
        /// </summary>
        private static async Task PrintQualityAsync(IConfiguration configuration, Ranking ranking, SecCompanyFactsSource quality, SqlRankingStore? store, int top, CancellationToken cancellationToken)
        {
            var ranked = await RankByQualityAsync(ranking, quality, cancellationToken).ConfigureAwait(false);
            var examined = Math.Min(QualityRules.Universe, ranking.Companies.Count);
            var byReturnOnAssets = ranked.Count(row => row.Kind == QualityRules.ReturnOnAssets);
            Console.WriteLine();
            Console.WriteLine($"Quality ({QualityRules.IndexCode}) of {ranking.RankingDay:yyyy-MM-dd}: the {examined} largest examined, {ranked.Count} ranked ({ranked.Count - byReturnOnAssets} by gross profit ÷ assets, {byReturnOnAssets} by return on assets), {examined - ranked.Count} with no fiscal year to measure.");
            var places = ranking.Companies.Select((company, index) => (company.Cik, Place: index + 1)).Where(row => row.Cik.Length > 0).DistinctBy(row => row.Cik).ToDictionary(row => row.Cik, row => row.Place, StringComparer.Ordinal);
            foreach (var row in ranked.Take(top))
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{row.Rank,4}  {row.Company.Code,-7} {Shorten(row.Company.Name),-40} {(row.Kind == QualityRules.ReturnOnAssets ? "ROA " : "GP/A"),-4} {row.Value,8:0.0000}  FY {row.FiscalYearEnd:yyyy-MM-dd}   size #{places.GetValueOrDefault(row.Company.Cik)}"));
            }

            if (configuration["csv"] is { Length: > 0 } csv)
            {
                await System.IO.File.WriteAllLinesAsync(
                    csv,
                    ["rank,code,cik,kind,value,percentile,fiscal_year_end,market_value", .. ranked.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row.Rank},{row.Company.Code},{row.Company.Cik},{row.Kind},{row.Value:R},{row.Percentile:R},{row.FiscalYearEnd:yyyy-MM-dd},{row.Company.Value}"))],
                    cancellationToken).ConfigureAwait(false);
                Console.WriteLine($"Written: {csv}");
            }

            if (store is not null)
            {
                await store.SaveAsync(QualityRules.IndexCode, ToStored(ranking, ranked), cancellationToken).ConfigureAwait(false);
                Console.WriteLine($"Kept in the ledger's database under {QualityRules.IndexCode}: its top {Keep}.");
            }
        }

        /// <summary>
        /// The corporate-action audit of every company that reached the top places in any ranking printed: each split
        /// checked against the closes and the value, each unexplained jump in the share count named.
        /// </summary>
        private static async Task PrintAuditAsync(RankingBuilder builder, IRankingSource source, HashSet<string> ranked, DateOnly from, DateOnly to, CancellationToken cancellationToken)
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
