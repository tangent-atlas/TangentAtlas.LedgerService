// <copyright file="EodhdArchiveFeed.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The archive's feed from EODHD: each answer read into the archive's records as the vendor wrote it (its codes, its
    /// ratios, its currencies).  The token goes in each address and never into a message; a request that fails says which
    /// one without it.  A rate limit or a server error is asked again a few times; anything else is the caller's to see.
    /// </summary>
    public sealed class EodhdArchiveFeed : IArchiveFeed
    {
        private const int Attempts = 4;

        private readonly HttpClient httpClient;

        private readonly MarketHistoryOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="EodhdArchiveFeed"/> class.
        /// </summary>
        /// <param name="httpClient">The client.</param>
        /// <param name="options">The vendor's address and token.</param>
        public EodhdArchiveFeed(HttpClient httpClient, MarketHistoryOptions options)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrEmpty(options.EodhdApiToken))
            {
                throw new InvalidOperationException("MarketHistory:EodhdApiToken is not set.");
            }
        }

        /// <inheritdoc/>
        public string Exchange => "US";

        /// <summary>Gets or sets how long to wait before asking again (tests set it to nothing).</summary>
        public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>Reads a bar array (a listing's range, or a day's bulk file); rows without a date or a close are left out.</summary>
        /// <param name="rows">The vendor's array.</param>
        /// <param name="exchange">The exchange the rows belong to.</param>
        /// <param name="code">The listing, for a range; null reads each row's own code.</param>
        /// <param name="onlyDay">A day's bulk file answers a closed day with the last day open: only rows dated this day count.</param>
        /// <returns>The bars.</returns>
        public static IReadOnlyList<ArchivedBar> ReadBars(JsonElement rows, string exchange, string? code, DateOnly? onlyDay)
        {
            var bars = new List<ArchivedBar>();
            foreach (var row in Rows(rows))
            {
                var rowCode = code ?? Text(Property(row, "code")).Trim();
                if (rowCode.Length == 0 || !TryDay(Property(row, "date"), out var date) || (onlyDay is { } day && date != day))
                {
                    continue;
                }

                var close = Number(Property(row, "close"));
                if (close is not > 0m)
                {
                    continue;
                }

                bars.Add(new ArchivedBar(
                    rowCode,
                    exchange,
                    date,
                    Number(Property(row, "open")) ?? 0m,
                    Number(Property(row, "high")) ?? 0m,
                    Number(Property(row, "low")) ?? 0m,
                    close.Value,
                    Number(Property(row, "adjusted_close")) ?? close.Value,
                    (long)(Number(Property(row, "volume")) ?? 0m)));
            }

            return [.. bars.DistinctBy(bar => (bar.Code, bar.Date))];
        }

        /// <summary>Reads a dividend array (a listing's, or a day's bulk file); rows without a day or an amount are left out.</summary>
        /// <param name="rows">The vendor's array.</param>
        /// <param name="exchange">The exchange.</param>
        /// <param name="code">The listing, for a listing's rows; null reads each row's own code.</param>
        /// <returns>The dividends.</returns>
        public static IReadOnlyList<ArchivedDividend> ReadDividends(JsonElement rows, string exchange, string? code)
        {
            var dividends = new List<ArchivedDividend>();
            foreach (var row in Rows(rows))
            {
                var rowCode = code ?? Text(Property(row, "code")).Trim();
                var value = Number(Property(row, "value")) ?? Number(Property(row, "dividend"));
                if (rowCode.Length == 0 || !TryDay(Property(row, "date"), out var exDate) || value is not > 0m)
                {
                    continue;
                }

                var currency = Text(Property(row, "currency")).Trim();
                var period = Text(Property(row, "period")).Trim();
                dividends.Add(new ArchivedDividend(
                    rowCode,
                    exchange,
                    exDate,
                    value.Value,
                    Number(Property(row, "unadjustedValue")) ?? value.Value,
                    currency.Length == 0 ? "USD" : currency,
                    MaybeDay(Property(row, "declarationDate")),
                    MaybeDay(Property(row, "recordDate")),
                    MaybeDay(Property(row, "paymentDate")),
                    period.Length == 0 ? null : period));
            }

            return [.. dividends.DistinctBy(dividend => (dividend.Code, dividend.ExDate))];
        }

        /// <summary>Reads a split array (a listing's, or a day's bulk file); the ratio stays as the vendor writes it.</summary>
        /// <param name="rows">The vendor's array.</param>
        /// <param name="exchange">The exchange.</param>
        /// <param name="code">The listing, for a listing's rows; null reads each row's own code.</param>
        /// <returns>The splits.</returns>
        public static IReadOnlyList<ArchivedSplit> ReadSplits(JsonElement rows, string exchange, string? code)
        {
            var splits = new List<ArchivedSplit>();
            foreach (var row in Rows(rows))
            {
                var rowCode = code ?? Text(Property(row, "code")).Trim();
                var ratio = Text(Property(row, "split")).Trim();
                if (rowCode.Length > 0 && ratio.Length > 0 && TryDay(Property(row, "date"), out var date))
                {
                    splits.Add(new ArchivedSplit(rowCode, exchange, date, ratio));
                }
            }

            return [.. splits.DistinctBy(split => (split.Code, split.Date))];
        }

        /// <summary>Reads a symbol list.</summary>
        /// <param name="rows">The vendor's array.</param>
        /// <param name="exchange">The exchange the list is for.</param>
        /// <param name="delisted">Whether it is the delisted list.</param>
        /// <returns>The listings.</returns>
        public static IReadOnlyList<ArchivedListing> ReadListings(JsonElement rows, string exchange, bool delisted)
        {
            var listings = new List<ArchivedListing>();
            foreach (var row in Rows(rows))
            {
                var code = Text(Property(row, "Code")).Trim();
                if (code.Length == 0)
                {
                    continue;
                }

                var isin = Text(Property(row, "Isin")).Trim();
                listings.Add(new ArchivedListing(
                    code,
                    exchange,
                    Text(Property(row, "Name")).Trim(),
                    Text(Property(row, "Exchange")).Trim(),
                    Text(Property(row, "Country")).Trim(),
                    Text(Property(row, "Currency")).Trim(),
                    Text(Property(row, "Type")).Trim(),
                    isin.Length == 0 ? null : isin,
                    delisted));
            }

            return [.. listings.DistinctBy(listing => listing.Code)];
        }

        /// <summary>
        /// Reads the share counts a fundamentals answer gives: <c>outstandingShares</c>, quarterly and annual (each an object
        /// of rows or an array; a row has <c>dateFormatted</c> and <c>shares</c>).
        /// </summary>
        /// <param name="code">The listing.</param>
        /// <param name="exchange">The exchange.</param>
        /// <param name="body">The answer as it came.</param>
        /// <returns>The counts; none when the answer has none or is not JSON.</returns>
        public static IReadOnlyList<ArchivedShareCount> ReadShareCounts(string code, string exchange, byte[] body)
        {
            ArgumentNullException.ThrowIfNull(body);
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(body);
            }
            catch (JsonException)
            {
                return [];
            }

            using (document)
            {
                var shares = Property(document.RootElement, "outstandingShares");
                var counts = new List<ArchivedShareCount>();
                foreach (var (name, period) in new[] { ("quarterly", ArchivePeriod.Quarterly), ("annual", ArchivePeriod.Annual) })
                {
                    foreach (var row in Rows(Property(shares, name)))
                    {
                        if (TryDay(Property(row, "dateFormatted"), out var end) && Number(Property(row, "shares")) is > 0m and var count)
                        {
                            counts.Add(new ArchivedShareCount(code, exchange, end, period, count));
                        }
                    }
                }

                return [.. counts.DistinctBy(count => (count.PeriodEnd, count.Period))];
            }
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedBar>> GetBarsAsync(string code, DateOnly from, DateOnly through, CancellationToken cancellationToken)
        {
            var request = $"eod/{this.Symbol(code)}?from={Day(from)}&to={Day(through)}";
            using var answer = await this.GetAsync(request, 1, cancellationToken).ConfigureAwait(false);
            return answer.As(ReadBars(answer.Root, this.Exchange, code, null));
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedBar>> GetDayBarsAsync(DateOnly day, CancellationToken cancellationToken)
        {
            var request = $"eod-bulk-last-day/{this.Exchange}?date={Day(day)}";
            using var answer = await this.GetAsync(request, 100, cancellationToken).ConfigureAwait(false);
            return answer.As(ReadBars(answer.Root, this.Exchange, null, day));
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedDividend>> GetDividendsAsync(string code, DateOnly from, CancellationToken cancellationToken)
        {
            var request = $"div/{this.Symbol(code)}?from={Day(from)}";
            using var answer = await this.GetAsync(request, 1, cancellationToken).ConfigureAwait(false);
            return answer.As(ReadDividends(answer.Root, this.Exchange, code));
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedDividend>> GetDayDividendsAsync(DateOnly day, CancellationToken cancellationToken)
        {
            var request = $"eod-bulk-last-day/{this.Exchange}?type=dividends&date={Day(day)}";
            using var answer = await this.GetAsync(request, 100, cancellationToken).ConfigureAwait(false);
            return answer.As([.. ReadDividends(answer.Root, this.Exchange, null).Where(dividend => dividend.ExDate == day)]);
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedSplit>> GetSplitsAsync(string code, CancellationToken cancellationToken)
        {
            var request = $"splits/{this.Symbol(code)}?from=1900-01-01";
            using var answer = await this.GetAsync(request, 1, cancellationToken).ConfigureAwait(false);
            return answer.As(ReadSplits(answer.Root, this.Exchange, code));
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedSplit>> GetDaySplitsAsync(DateOnly day, CancellationToken cancellationToken)
        {
            var request = $"eod-bulk-last-day/{this.Exchange}?type=splits&date={Day(day)}";
            using var answer = await this.GetAsync(request, 100, cancellationToken).ConfigureAwait(false);
            return answer.As([.. ReadSplits(answer.Root, this.Exchange, null).Where(split => split.Date == day)]);
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<ArchivedListing>> GetListingsAsync(bool delisted, CancellationToken cancellationToken)
        {
            var request = $"exchange-symbol-list/{this.Exchange}{(delisted ? "?delisted=1" : string.Empty)}";
            using var answer = await this.GetAsync(request, 1, cancellationToken).ConfigureAwait(false);
            return answer.As(ReadListings(answer.Root, this.Exchange, delisted));
        }

        /// <inheritdoc/>
        public async Task<FeedAnswer<byte[]>> GetFundamentalsAsync(string code, CancellationToken cancellationToken)
        {
            var request = $"fundamentals/{this.Symbol(code)}";
            using var answer = await this.GetAsync(request, 10, cancellationToken).ConfigureAwait(false);
            return new FeedAnswer<byte[]>(answer.Found ? [answer.Body] : [], answer.Calls, request, answer.Found);
        }

        private static IEnumerable<JsonElement> Rows(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Array => element.EnumerateArray(),
            JsonValueKind.Object => element.EnumerateObject().Select(property => property.Value),
            _ => [],
        };

        private static JsonElement Property(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

        private static string Text(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => element.GetRawText(),
            _ => string.Empty,
        };

        private static decimal? Number(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Number when element.TryGetDecimal(out var value) => value,
            JsonValueKind.String when decimal.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) => value,
            _ => null,
        };

        private static bool TryDay(JsonElement element, out DateOnly day) =>
            DateOnly.TryParseExact(Text(element), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day);

        private static DateOnly? MaybeDay(JsonElement element) => TryDay(element, out var day) ? day : null;

        private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private string Symbol(string code) => Uri.EscapeDataString($"{code}.{this.Exchange}");

        private async Task<Answer> GetAsync(string request, int calls, CancellationToken cancellationToken)
        {
            var separator = request.Contains('?', StringComparison.Ordinal) ? '&' : '?';
            var address = new Uri(this.options.EodhdAddress, $"{request}{separator}fmt=json&api_token={Uri.EscapeDataString(this.options.EodhdApiToken!)}");
            for (var attempt = 1; ; attempt++)
            {
                using var response = await this.httpClient.GetAsync(address, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return new Answer(request, 1, false, [], default, null);
                }

                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                    var document = body.Length == 0 ? null : JsonDocument.Parse(body);
                    return new Answer(request, calls, true, body, document?.RootElement ?? default, document);
                }

                var retry = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
                if (!retry || attempt == Attempts)
                {
                    // The address carries the token: say which request failed without it.
                    throw new HttpRequestException($"EODHD {request}: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
                }

                await Task.Delay(this.RetryDelay * attempt, cancellationToken).ConfigureAwait(false);
            }
        }

        private sealed record Answer(string Request, int Calls, bool Found, byte[] Body, JsonElement Root, JsonDocument? Document) : IDisposable
        {
            public FeedAnswer<T> As<T>(IReadOnlyList<T> rows) => new(rows, this.Calls, this.Request, this.Found);

            public void Dispose() => this.Document?.Dispose();
        }
    }
}
