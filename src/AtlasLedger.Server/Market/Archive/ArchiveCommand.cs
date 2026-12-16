// <copyright file="ArchiveCommand.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Configuration;

    /// <summary>
    /// The <c>fill-archive</c> command: runs the archive's writer (<see cref="ArchiveWriter"/>) once, within a call budget,
    /// and prints what it did and what is left.  Run it again to go on; it fetches only what the archive lacks.
    /// <list type="bullet">
    /// <item><c>--plan true</c>: spends nothing; prints what is missing and what it would cost.</item>
    /// <item><c>--budget 20000</c>: the calls this run may spend (default 5,000).</item>
    /// <item><c>--steps listings,days,history,fundamentals</c>: which to do, in that order (default: all).</item>
    /// <item><c>--from 2019-01-01</c>: the first day of each listing's history (default 2019-01-01).</item>
    /// <item><c>--days-from 2026-10-16</c>: the first day whose bulk files are kept (default 60 days back): the years before come from each listing's history, one call each, not 300 calls a day.</item>
    /// <item><c>--types "Common Stock,ETF,Preferred Stock"</c>: which listings' history to keep (the vendor's types).</item>
    /// <item><c>--venues "NYSE,NASDAQ"</c>: which venues' listings (NYSE and Nasdaq, the ranking's exchanges; add "NYSE ARCA" for funds).</item>
    /// <item><c>--fundamentals-types "Common Stock"</c> and <c>--top 2500</c>: which listings' fundamentals, the most traded first.</item>
    /// <item><c>--refresh-days 30</c>: fetch the last days' bulk files again, adding what differs.</item>
    /// </list>
    /// The database is <c>--ConnectionStrings:Ledger</c>; the token is as for <c>rank</c> (tools\Fill-Archive.ps1 sets both).
    /// </summary>
    public static class ArchiveCommand
    {
        /// <summary>The command's name.</summary>
        public const string Name = "fill-archive";

        private static readonly string[] AllSteps = ["listings", "days", "history", "fundamentals"];

        /// <summary>Runs the command.</summary>
        /// <param name="args">Its arguments.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>A task that completes when it has printed.</returns>
        public static async Task RunAsync(string[] args, CancellationToken cancellationToken)
        {
            try
            {
                await FillAsync(args, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException or Microsoft.Data.SqlClient.SqlException)
            {
                Console.Error.WriteLine(exception.Message);
                Environment.ExitCode = 1;
            }
        }

        private static async Task FillAsync(string[] args, CancellationToken cancellationToken)
        {
            var configuration = new ConfigurationBuilder().AddEnvironmentVariables().AddCommandLine(args).Build();
            var connection = configuration.GetConnectionString(Persistence.PersistenceOptions.ConnectionName);
            if (string.IsNullOrEmpty(connection))
            {
                throw new InvalidOperationException("Pass the ledger's database: --ConnectionStrings:Ledger (tools\\Fill-Archive.ps1 does).");
            }

            var plan = string.Equals(configuration["plan"], "true", StringComparison.OrdinalIgnoreCase);
            var from = DateOnly.Parse(configuration["from"] ?? "2019-01-01", CultureInfo.InvariantCulture);
            var steps = (configuration["steps"] ?? string.Join(',', AllSteps)).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var unknown = steps.Except(AllSteps).ToArray();
            if (unknown.Length > 0)
            {
                throw new InvalidOperationException($"Unknown step {unknown[0]}; the steps are {string.Join(", ", AllSteps)}.");
            }

            var historyTypes = Types(configuration["types"] ?? "Common Stock,ETF,Preferred Stock");
            var venues = Types(configuration["venues"] ?? "NYSE,NASDAQ");
            var fundamentalsTypes = Types(configuration["fundamentals-types"] ?? "Common Stock");
            var top = int.Parse(configuration["top"] ?? "2500", CultureInfo.InvariantCulture);
            var refreshDays = int.Parse(configuration["refresh-days"] ?? "0", CultureInfo.InvariantCulture);
            var budget = new CallBudget(plan ? 0 : int.Parse(configuration["budget"] ?? "5000", CultureInfo.InvariantCulture));
            var through = MarketCalendar.LatestClosedDay(DateTimeOffset.UtcNow, new MarketHistoryOptions().ClosesPublishedAfter);
            var daysFrom = DateOnly.Parse(configuration["days-from"] ?? through.AddDays(-60).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);

            var options = new MarketHistoryOptions
            {
                EodhdApiToken = configuration["MarketHistory:EodhdApiToken"] is { Length: > 0 } token ? token : configuration["EODHD_API_TOKEN"],
            };
            using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(180) };
            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("TangentAtlas-Ledger/1.0");
            var archive = new SqlMarketArchive(connection);
            var writer = new ArchiveWriter(archive, new EodhdArchiveFeed(httpClient, options), budget);
            Console.WriteLine($"Archive through {through:yyyy-MM-dd}, from {from:yyyy-MM-dd}; {(plan ? "plan only, no calls" : $"budget {budget.Limit:N0} calls")}.");

            try
            {
                if (plan)
                {
                    await PrintPlanAsync(archive, writer, from, daysFrom, through, historyTypes, venues, fundamentalsTypes, top, steps, cancellationToken).ConfigureAwait(false);
                    return;
                }

                if (steps.Contains("listings"))
                {
                    Console.WriteLine($"listings: {await writer.FillListingsAsync(cancellationToken).ConfigureAwait(false):N0} added or changed.");
                }

                if (steps.Contains("days"))
                {
                    var progress = await writer.FillDaysAsync(daysFrom, through, false, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"days: {progress.Done:N0} filled, {progress.Left:N0} left.");
                    if (refreshDays > 0)
                    {
                        var recent = await writer.FillDaysAsync(through.AddDays(-refreshDays), through, true, cancellationToken).ConfigureAwait(false);
                        Console.WriteLine($"days fetched again: {recent.Done:N0}, {recent.Left:N0} left.");
                    }
                }

                if (steps.Contains("history"))
                {
                    var progress = await writer.BackfillAsync(from, through, historyTypes, venues, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"history: {progress.Done:N0} listings filled, {progress.Left:N0} left.");
                }

                if (steps.Contains("fundamentals"))
                {
                    var codes = await MostTradedAsync(archive, through, fundamentalsTypes, top, cancellationToken).ConfigureAwait(false);
                    var progress = await writer.FillFundamentalsAsync(codes, false, cancellationToken).ConfigureAwait(false);
                    Console.WriteLine($"fundamentals: {progress.Done:N0} companies filled, {progress.Left:N0} left.");
                }
            }
            finally
            {
                var usage = writer.Usage();
                Console.WriteLine();
                Console.WriteLine($"EODHD: {usage.Sum(row => row.Requests):N0} requests, {usage.Sum(row => row.Calls):N0} API calls of {budget.Limit:N0} ({string.Join(", ", usage.Select(row => $"{row.Endpoint} {row.Requests:N0}×{row.Calls / Math.Max(row.Requests, 1)}"))}).");
            }
        }

        private static HashSet<string> Types(string list) =>
            new(list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), StringComparer.OrdinalIgnoreCase);

        /// <summary>The codes of the listings of the types wanted, the most traded by value on the day first.</summary>
        private static async Task<IReadOnlyList<string>> MostTradedAsync(SqlMarketArchive archive, DateOnly day, IReadOnlySet<string> types, int top, CancellationToken cancellationToken)
        {
            var listings = (await archive.ReadListingsAsync("US", null, cancellationToken).ConfigureAwait(false))
                .Where(listing => types.Contains(listing.Type) && !listing.IsDelisted)
                .ToDictionary(listing => listing.Code, StringComparer.Ordinal);
            var bars = await archive.ReadDayAsync("US", day, null, cancellationToken).ConfigureAwait(false);
            return [.. bars.Where(bar => listings.ContainsKey(bar.Code)).OrderByDescending(bar => bar.Close * bar.Volume).Take(top).Select(bar => bar.Code)];
        }

        private static async Task PrintPlanAsync(SqlMarketArchive archive, ArchiveWriter writer, DateOnly from, DateOnly daysFrom, DateOnly through, IReadOnlySet<string> historyTypes, IReadOnlySet<string> venues, IReadOnlySet<string> fundamentalsTypes, int top, string[] steps, CancellationToken cancellationToken)
        {
            var total = 0;
            if (steps.Contains("listings"))
            {
                total += 2;
                Console.WriteLine("listings: 2 calls.");
            }

            if (steps.Contains("days"))
            {
                var days = await writer.MissingDaysAsync(daysFrom, through, cancellationToken).ConfigureAwait(false);
                total += days.Count * 300;
                Console.WriteLine($"days: {days.Count:N0} market days missing, {days.Count * 300:N0} calls{(days.Count > 0 ? $" ({days[0]:yyyy-MM-dd} to {days[^1]:yyyy-MM-dd})" : string.Empty)}.");
            }

            if (steps.Contains("history"))
            {
                var listings = await writer.UncoveredListingsAsync(from, historyTypes, venues, cancellationToken).ConfigureAwait(false);
                total += listings.Count * 3;
                Console.WriteLine($"history: {listings.Count:N0} listings uncovered, up to {listings.Count * 3:N0} calls (3 each). Needs the listings first.");
            }

            if (steps.Contains("fundamentals"))
            {
                var codes = await MostTradedAsync(archive, through, fundamentalsTypes, top, cancellationToken).ConfigureAwait(false);
                var needed = 0;
                foreach (var code in codes)
                {
                    if (await archive.ReadFundamentalsAsync(code, "US", ArchiveWriter.AllSections, null, cancellationToken).ConfigureAwait(false) is null)
                    {
                        needed++;
                    }
                }

                total += needed * 10;
                Console.WriteLine($"fundamentals: {needed:N0} of the {codes.Count:N0} most traded companies not kept, {needed * 10:N0} calls (10 each).");
            }

            Console.WriteLine($"Total: up to {total:N0} calls.");
        }
    }
}
