// <copyright file="SecurityList.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Collections.Immutable;
    using System.Globalization;
    using System.Linq;
    using System.Net.Http;
    using System.Net.Http.Json;
    using System.Text.Json.Serialization;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// A security listed on a US exchange, as the vendor's list names it.
    /// </summary>
    /// <param name="Code">Its ticker (BRK-B).</param>
    /// <param name="Name">Its name (Microsoft Corporation).</param>
    /// <param name="AssetType">What it is: a company's shares or a fund (an ETF is a fund).</param>
    /// <param name="Exchange">The exchange it is listed on (NASDAQ, NYSE, NYSE ARCA).</param>
    /// <param name="Currency">The currency it trades in.</param>
    public sealed record ListedSecurity(string Code, string Name, AssetType AssetType, string Exchange, string Currency);

    /// <summary>
    /// Where the list of US securities comes from.
    /// </summary>
    public interface ISecurityListSource
    {
        /// <summary>
        /// Every security listed on a US exchange that the site offers: shares and exchange-traded funds on the national
        /// exchanges (not over the counter).
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The list.</returns>
        Task<IReadOnlyList<ListedSecurity>> GetUsAsync(CancellationToken cancellationToken);
    }

    /// <summary>
    /// The list of US securities from EODHD's exchange symbol list (one request a day).  Shares (common and preferred) and
    /// exchange-traded funds on NYSE, Nasdaq, NYSE Arca, NYSE American and Cboe BZX; over-the-counter and pink-sheet
    /// listings, mutual funds, warrants and units are left out.  The list holds names and tickers, never prices.
    /// </summary>
    public sealed class EodhdSecurityListSource : ISecurityListSource
    {
        private static readonly HashSet<string> Exchanges = new(StringComparer.OrdinalIgnoreCase) { "NYSE", "NASDAQ", "NYSE ARCA", "NYSE MKT", "AMEX", "BATS" };

        private readonly HttpClient httpClient;

        private readonly MarketHistoryOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="EodhdSecurityListSource"/> class.
        /// </summary>
        /// <param name="httpClient">The client.</param>
        /// <param name="options">The vendor's address and token (the market history's).</param>
        public EodhdSecurityListSource(HttpClient httpClient, IOptions<MarketHistoryOptions> options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.httpClient = httpClient;
            this.options = options.Value;
        }

        /// <summary>
        /// What kind of asset a vendor's type is, or none for a type the site doesn't offer.
        /// </summary>
        /// <param name="type">EODHD's type: Common Stock, Preferred Stock, ETF, FUND and so on.</param>
        /// <returns>The kind, or null.</returns>
        public static AssetType? AssetTypeOf(string? type) => type?.Trim().ToUpperInvariant() switch
        {
            "COMMON STOCK" or "PREFERRED STOCK" => AssetType.Equity,
            "ETF" => AssetType.Fund,
            _ => null,
        };

        /// <summary>
        /// Whether a vendor's row is one the site offers: a national exchange, a type it knows, and a name.
        /// </summary>
        /// <param name="exchange">The exchange.</param>
        /// <param name="type">The type.</param>
        /// <param name="name">The name.</param>
        /// <returns>Whether it is offered.</returns>
        public static bool IsOffered(string? exchange, string? type, string? name) =>
            exchange is not null && Exchanges.Contains(exchange.Trim()) && AssetTypeOf(type) is not null && !string.IsNullOrWhiteSpace(name);

        /// <inheritdoc/>
        public async Task<IReadOnlyList<ListedSecurity>> GetUsAsync(CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(this.options.EodhdApiToken))
            {
                throw new InvalidOperationException("MarketHistory:EodhdApiToken is not set.");
            }

            var address = new Uri(this.options.EodhdAddress, $"exchange-symbol-list/US?fmt=json&api_token={Uri.EscapeDataString(this.options.EodhdApiToken)}");
            using var response = await this.httpClient.GetAsync(address, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // The address carries the token: say which request failed without it.
                throw new HttpRequestException($"EODHD exchange-symbol-list: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
            }

            var rows = await response.Content.ReadFromJsonAsync<List<SymbolRow>>(cancellationToken).ConfigureAwait(false) ?? [];
            return
            [
                .. rows
                    .Where(row => !string.IsNullOrWhiteSpace(row.Code) && IsOffered(row.Exchange, row.Type, row.Name))
                    .Select(row => new ListedSecurity(row.Code!.Trim().ToUpperInvariant(), row.Name!.Trim(), AssetTypeOf(row.Type)!.Value, row.Exchange!.Trim(), string.IsNullOrWhiteSpace(row.Currency) ? "USD" : row.Currency.Trim()))
                    .DistinctBy(security => security.Code),
            ];
        }

        private sealed record SymbolRow(
            [property: JsonPropertyName("Code")] string? Code,
            [property: JsonPropertyName("Name")] string? Name,
            [property: JsonPropertyName("Exchange")] string? Exchange,
            [property: JsonPropertyName("Currency")] string? Currency,
            [property: JsonPropertyName("Type")] string? Type);
    }

    /// <summary>
    /// The US securities the site offers, held once for the whole server (public reference data licensed to Tangent Atlas,
    /// not a customer's): replaced whole when the list is reloaded, read without locks, never persisted.  Searched as
    /// investment sites do: every word typed must match the ticker, the name or the kind; the exact ticker first, then a
    /// ticker starting with it, a word of the name starting with it, the name containing it, the kind; ties to the shorter
    /// ticker.
    /// </summary>
    public sealed class SecurityList
    {
        /// <summary>The most matches a search returns.</summary>
        public const int MostResults = 20;

        private static readonly char[] NameBreaks = [' ', '.', ',', '&', '-', '(', ')', '/'];

        private Entry[] entries = [];

        /// <summary>
        /// Gets how many securities it holds.
        /// </summary>
        public int Count => Volatile.Read(ref this.entries).Length;

        /// <summary>
        /// Gets when it was last loaded, if ever.
        /// </summary>
        public DateTimeOffset? LoadedAt { get; private set; }

        /// <summary>
        /// Replaces the list.
        /// </summary>
        /// <param name="securities">The new list.</param>
        /// <param name="loadedAt">When it was loaded.</param>
        public void Replace(IEnumerable<ListedSecurity> securities, DateTimeOffset loadedAt)
        {
            ArgumentNullException.ThrowIfNull(securities);
            var built = securities.DistinctBy(security => security.Code).Select(security => new Entry(security)).ToArray();
            Volatile.Write(ref this.entries, built);
            this.LoadedAt = loadedAt;
        }

        /// <summary>
        /// The securities with these tickers, those it has.
        /// </summary>
        /// <param name="codes">The tickers.</param>
        /// <returns>The securities, in the order asked.</returns>
        public IReadOnlyList<ListedSecurity> Find(IEnumerable<string> codes)
        {
            ArgumentNullException.ThrowIfNull(codes);
            var byCode = Volatile.Read(ref this.entries).ToDictionary(entry => entry.Security.Code, entry => entry.Security, StringComparer.OrdinalIgnoreCase);
            return [.. codes.Select(code => byCode.GetValueOrDefault(code.Trim())).OfType<ListedSecurity>()];
        }

        /// <summary>
        /// The best matches for what was typed, best first; none for an empty query.
        /// </summary>
        /// <param name="query">What was typed.</param>
        /// <param name="most">The most to return.</param>
        /// <returns>The matches.</returns>
        public IReadOnlyList<ListedSecurity> Search(string? query, int most = MostResults)
        {
            var words = (query ?? string.Empty).Trim().ToLower(CultureInfo.InvariantCulture).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || most <= 0)
            {
                return [];
            }

            return
            [
                .. Volatile.Read(ref this.entries)
                    .Select(entry => (Entry: entry, Score: Score(words, entry)))
                    .Where(item => item.Score > 0)
                    .OrderByDescending(item => item.Score)
                    .ThenBy(item => item.Entry.Security.Code.Length)
                    .ThenBy(item => item.Entry.Security.Code, StringComparer.Ordinal)
                    .Take(Math.Min(most, MostResults))
                    .Select(item => item.Entry.Security),
            ];
        }

        /// <summary>
        /// How well every typed word matches a security: the sum of each word's score, or zero when any word misses.
        /// </summary>
        private static int Score(string[] words, Entry entry)
        {
            var total = 0;
            foreach (var word in words)
            {
                var score = entry.Code == word ? 100
                    : entry.Code.StartsWith(word, StringComparison.Ordinal) ? 80
                    : entry.NameWords.Any(part => part.StartsWith(word, StringComparison.Ordinal)) ? 60
                    : entry.Name.Contains(word, StringComparison.Ordinal) ? 40
                    : entry.KindWords.Any(part => part.StartsWith(word, StringComparison.Ordinal)) ? 30
                    : 0;
                if (score == 0)
                {
                    return 0;
                }

                total += score;
            }

            return total;
        }

        private sealed class Entry
        {
            public Entry(ListedSecurity security)
            {
                this.Security = security;
                this.Code = security.Code.ToLower(CultureInfo.InvariantCulture);
                this.Name = security.Name.ToLower(CultureInfo.InvariantCulture);
                this.NameWords = this.Name.Split(NameBreaks, StringSplitOptions.RemoveEmptyEntries);
                this.KindWords = security.AssetType == AssetType.Fund ? ["fund", "funds", "etf"] : ["stock", "stocks", "equity", "share", "shares"];
            }

            public ListedSecurity Security { get; }

            public string Code { get; }

            public string Name { get; }

            public string[] NameWords { get; }

            public string[] KindWords { get; }
        }
    }

    /// <summary>
    /// Loads the US list at startup and once a day after, from the vendor (EODHD), into the server's <see cref="SecurityList"/>.
    /// A failure keeps the list it has and tries again in an hour; with no vendor token it says so once and loads nothing.
    /// </summary>
    public sealed partial class SecurityListService : BackgroundService
    {
        private static readonly TimeSpan Daily = TimeSpan.FromHours(24);

        private static readonly TimeSpan AfterFailure = TimeSpan.FromHours(1);

        private readonly ISecurityListSource source;

        private readonly SecurityList list;

        private readonly MarketHistoryOptions options;

        private readonly TimeProvider timeProvider;

        private readonly ILogger<SecurityListService> logger;

        /// <summary>
        /// Initializes a new instance of the <see cref="SecurityListService"/> class.
        /// </summary>
        /// <param name="source">Where the list comes from.</param>
        /// <param name="list">The server's list.</param>
        /// <param name="options">The vendor's token (the market history's).</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="logger">The log.</param>
        public SecurityListService(ISecurityListSource source, SecurityList list, IOptions<MarketHistoryOptions> options, TimeProvider timeProvider, ILogger<SecurityListService> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.source = source;
            this.list = list;
            this.options = options.Value;
            this.timeProvider = timeProvider;
            this.logger = logger;
        }

        /// <summary>
        /// Loads the list once.
        /// </summary>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>Whether it loaded.</returns>
        public async Task<bool> LoadAsync(CancellationToken cancellationToken)
        {
            try
            {
                var securities = await this.source.GetUsAsync(cancellationToken).ConfigureAwait(false);
                this.list.Replace(securities, this.timeProvider.GetUtcNow());
                this.LogLoaded(securities.Count);
                return true;
            }
            catch (Exception exception) when (exception is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Text.Json.JsonException && !cancellationToken.IsCancellationRequested)
            {
                this.LogFailed(exception.Message, this.list.Count);
                return false;
            }
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            if (string.IsNullOrEmpty(this.options.EodhdApiToken))
            {
                this.LogNoToken();
                return;
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                var loaded = await this.LoadAsync(stoppingToken).ConfigureAwait(false);
                try
                {
                    await Task.Delay(loaded ? Daily : AfterFailure, this.timeProvider, stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Security list: loaded {Count} US securities.")]
        private partial void LogLoaded(int count);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Security list: loading failed ({Reason}); keeping the {Count} it has, trying again in an hour.")]
        private partial void LogFailed(string reason, int count);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Security list: MarketHistory:EodhdApiToken is not set; the search offers only each household's own securities.")]
        private partial void LogNoToken();
    }
}
