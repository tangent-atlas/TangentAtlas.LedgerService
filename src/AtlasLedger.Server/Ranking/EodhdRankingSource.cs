// <copyright file="EodhdRankingSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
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
    using AtlasLedger.Server.Market;

    /// <summary>
    /// The ranking's inputs from EODHD, read as the forward test reads them (<c>forward/eodhd.py</c>): the whole market's
    /// closes for a day, the symbol lists, each company's General data, quarterly share counts and splits, and its first close.
    /// The token goes in each address and never into a message.
    /// </summary>
    public sealed class EodhdRankingSource : IRankingSource
    {
        private const int Attempts = 6;

        private static readonly HashSet<string> UnitedStates = new(["US", "USA", "UNITED STATES", "UNITED STATES OF AMERICA"], StringComparer.OrdinalIgnoreCase);

        private readonly HttpClient httpClient;

        private readonly MarketHistoryOptions options;

        private readonly Dictionary<string, (int Requests, int Calls)> usage = new(StringComparer.Ordinal);

        /// <summary>
        /// Initializes a new instance of the <see cref="EodhdRankingSource"/> class.
        /// </summary>
        /// <param name="httpClient">The client.</param>
        /// <param name="options">The vendor's address and token.</param>
        public EodhdRankingSource(HttpClient httpClient, MarketHistoryOptions options)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            this.options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrEmpty(options.EodhdApiToken))
            {
                throw new InvalidOperationException("MarketHistory:EodhdApiToken is not set.");
            }
        }

        /// <summary>Gets or sets the first day a split's closes are fetched to check it (a ranking since 2021 needs none earlier).</summary>
        public DateOnly SplitEvidenceFrom { get; set; } = new(2020, 1, 1);

        /// <summary>
        /// The head office's country from the company's address: "US" for the United States, otherwise as the vendor names it,
        /// empty when there is no address.  Not CountryISO, which the vendor sets to "US" for every US listing.
        /// </summary>
        /// <param name="general">The company's General data.</param>
        /// <returns>The country.</returns>
        public static string HeadOffice(JsonElement general)
        {
            var country = Text(Property(Property(general, "AddressData"), "Country")).Trim();
            return UnitedStates.Contains(country) ? "US" : country;
        }

        /// <summary>Reads a company's General data and share counts, defensively (the vendor sends "NA", lists or nothing).</summary>
        /// <param name="code">The listing.</param>
        /// <param name="general">Its General data.</param>
        /// <param name="shares">Its outstandingShares data.</param>
        /// <param name="firstClose">Its first close.</param>
        /// <param name="splits">Its splits.</param>
        /// <param name="sharesStats">Its SharesStats data (the count today), if asked for.</param>
        /// <returns>The facts.</returns>
        public static CompanyFacts ParseCompany(string code, JsonElement general, JsonElement shares, DateOnly? firstClose, IReadOnlyList<ShareSplit> splits, JsonElement sharesStats = default)
        {
            var homeCategory = Text(Property(general, "HomeCategory"));
            var type = homeCategory.StartsWith("ADR", StringComparison.OrdinalIgnoreCase) ? "Depositary Receipt" : Text(Property(general, "Type"));
            var quarterly = Property(shares, "quarterly");
            if (quarterly.ValueKind == JsonValueKind.Undefined)
            {
                quarterly = Property(shares, "quarters");
            }

            var rows = quarterly.ValueKind switch
            {
                JsonValueKind.Object => quarterly.EnumerateObject().Select(property => property.Value),
                JsonValueKind.Array => quarterly.EnumerateArray(),
                _ => [],
            };
            var reported = new List<ReportedShares>();
            foreach (var row in rows)
            {
                if (DateOnly.TryParseExact(Text(Property(row, "dateFormatted")), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    && Number(Property(row, "shares")) is > 0m and var count)
                {
                    reported.Add(new ReportedShares(date, count));
                }
            }

            return new CompanyFacts(
                code,
                Text(Property(general, "CIK")).TrimStart('0'),
                Text(Property(general, "Name")),
                type,
                HeadOffice(general),
                Text(Property(general, "Exchange")),
                firstClose,
                [.. reported.OrderBy(row => row.Date)],
                splits,
                Number(Property(sharesStats, "SharesOutstanding")) is > 0m and var today ? today : null);
        }

        /// <summary>
        /// Reads the vendor's splits: rows of a date and "new/old" ("8.000000/1.000000"; "8:1" is read too).  A ratio of 1
        /// is no split; a day recorded twice counts once (the first record), so a duplicate never divides twice.
        /// </summary>
        /// <param name="splits">The vendor's answer.</param>
        /// <returns>The splits, oldest first, without their price evidence.</returns>
        public static IReadOnlyList<ShareSplit> ParseSplits(JsonElement splits)
        {
            if (splits.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var result = new List<ShareSplit>();
            foreach (var row in splits.EnumerateArray())
            {
                var parts = Text(Property(row, "split")).Split('/', ':');
                if (DateOnly.TryParseExact(Text(Property(row, "date")), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    && parts.Length == 2
                    && decimal.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var newShares)
                    && decimal.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var oldShares)
                    && newShares > 0m && oldShares > 0m && newShares != oldShares)
                {
                    result.Add(new ShareSplit(date, newShares / oldShares));
                }
            }

            return [.. result.DistinctBy(split => split.Date).OrderBy(split => split.Date)];
        }

        /// <summary>The raw close the trading day before a day ÷ the raw close that day (or the first after it).</summary>
        /// <param name="bars">The vendor's daily bars around the day.</param>
        /// <param name="day">The day.</param>
        /// <returns>The ratio, or null when there is no close on either side.</returns>
        public static decimal? PriceRatio(JsonElement bars, DateOnly day)
        {
            if (bars.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var closes = bars.EnumerateArray()
                .Select(row => (Ok: DateOnly.TryParseExact(Text(Property(row, "date")), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date), Date: date, Close: Number(Property(row, "close")) ?? 0m))
                .Where(row => row.Ok && row.Close > 0m)
                .OrderBy(row => row.Date)
                .ToList();
            var before = closes.LastOrDefault(row => row.Date < day);
            var after = closes.FirstOrDefault(row => row.Date >= day);
            return before.Ok && after.Ok ? before.Close / after.Close : null;
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<DailyBar>> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
        {
            var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            using var document = await this.GetAsync("eod-bulk-last-day/US", $"date={date}", cancellationToken).ConfigureAwait(false);
            if (document is null || document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            // A day the market was closed answers with the last day it was open: only rows dated that day count.
            return
            [
                .. document.RootElement.EnumerateArray()
                    .Where(row => Text(Property(row, "date")) == date)
                    .Select(row => new DailyBar(Code(Text(Property(row, "code"))), Number(Property(row, "close")) ?? 0m, Number(Property(row, "volume")) ?? 0m))
                    .Where(bar => bar.Code.Length > 0)
                    .DistinctBy(bar => bar.Code),
            ];
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyDictionary<string, VendorSymbol>> GetSymbolsAsync(CancellationToken cancellationToken)
        {
            var symbols = new Dictionary<string, VendorSymbol>(StringComparer.Ordinal);
            foreach (var delisted in new[] { false, true })
            {
                using var document = await this.GetAsync("exchange-symbol-list/US", delisted ? "delisted=1" : string.Empty, cancellationToken).ConfigureAwait(false);
                if (document?.RootElement.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var row in document.RootElement.EnumerateArray())
                {
                    var code = Code(Text(Property(row, "Code")));
                    if (code.Length > 0)
                    {
                        symbols.TryAdd(code, new VendorSymbol(code, Text(Property(row, "Type")), Text(Property(row, "Exchange")), delisted));
                    }
                }
            }

            return symbols;
        }

        /// <inheritdoc/>
        public async Task<CompanyFacts?> GetCompanyAsync(string code, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(code);
            var symbol = Uri.EscapeDataString(code + ".US");

            // The sections in one request (a fundamentals request costs 10 calls whatever it asks for).  The answer is an
            // object with one property for each section; an answer of one section alone is the General data, and the
            // shares are then asked for on their own.
            using var both = await this.GetAsync($"fundamentals/{symbol}", "filter=General,outstandingShares,SharesStats", cancellationToken).ConfigureAwait(false);
            if (both is null || both.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var firstClose = await this.FirstCloseAsync(symbol, cancellationToken).ConfigureAwait(false);
            using var splitRows = await this.GetAsync($"splits/{symbol}", "from=1900-01-01", cancellationToken).ConfigureAwait(false);
            var splits = new List<ShareSplit>();
            foreach (var split in ParseSplits(splitRows?.RootElement ?? default))
            {
                if (split.Date < this.SplitEvidenceFrom)
                {
                    splits.Add(split);   // too early to bear on a ranking: taken as recorded, no request
                    continue;
                }

                // The closes around it say whether it happened: one request each, a few for a company's whole life.
                var from = split.Date.AddDays(-10).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                var to = split.Date.AddDays(6).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                using var bars = await this.GetAsync($"eod/{symbol}", $"from={from}&to={to}", cancellationToken).ConfigureAwait(false);
                splits.Add(split with { PriceRatio = PriceRatio(bars?.RootElement ?? default, split.Date) });
            }

            if (both.RootElement.TryGetProperty("General", out var general))
            {
                return ParseCompany(code, general, Property(both.RootElement, "outstandingShares"), firstClose, splits, Property(both.RootElement, "SharesStats"));
            }

            using var shares = await this.GetAsync($"fundamentals/{symbol}", "filter=outstandingShares", cancellationToken).ConfigureAwait(false);
            return ParseCompany(code, both.RootElement, shares?.RootElement ?? default, firstClose, splits);
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<RawClose>> GetClosesAsync(string code, DateOnly first, DateOnly last, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(code);
            var query = string.Create(CultureInfo.InvariantCulture, $"from={first:yyyy-MM-dd}&to={last:yyyy-MM-dd}");
            using var bars = await this.GetAsync($"eod/{Uri.EscapeDataString(code + ".US")}", query, cancellationToken).ConfigureAwait(false);
            if (bars?.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return
            [
                .. bars.RootElement.EnumerateArray()
                    .Select(row => (Ok: DateOnly.TryParseExact(Text(Property(row, "date")), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date), Date: date, Close: Number(Property(row, "close")) ?? 0m))
                    .Where(row => row.Ok && row.Close > 0m)
                    .Select(row => new RawClose(row.Date, row.Close))
                    .OrderBy(row => row.Date),
            ];
        }

        /// <summary>
        /// The requests made so far and the API calls EODHD counts for them, by endpoint (fundamentals count 10 each, a
        /// day's bulk file 100, everything else 1): what a run cost, and the inventory of what we use.
        /// </summary>
        /// <returns>One row for each endpoint, the costliest first.</returns>
        public IReadOnlyList<(string Endpoint, int Requests, int Calls)> Usage()
        {
            lock (this.usage)
            {
                return [.. this.usage.Select(pair => (pair.Key, pair.Value.Requests, pair.Value.Calls)).OrderByDescending(row => row.Calls)];
            }
        }

        private static string Code(string code) => code.Trim().Replace('.', '-').ToUpperInvariant();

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

        /// <summary>
        /// The listing's first close: the first monthly bar finds the month, the daily bars around it the day.  Two small
        /// requests, once for each listing.
        /// </summary>
        private static int CallsFor(string endpoint) => endpoint switch
        {
            "fundamentals" => 10,
            "eod-bulk-last-day" => 100,
            _ => 1,
        };

        private async Task<DateOnly?> FirstCloseAsync(string symbol, CancellationToken cancellationToken)
        {
            using var months = await this.GetAsync($"eod/{symbol}", "period=m&from=1900-01-01", cancellationToken).ConfigureAwait(false);
            var month = months?.RootElement.ValueKind == JsonValueKind.Array
                ? months.RootElement.EnumerateArray().Select(row => Text(Property(row, "date"))).FirstOrDefault(date => date.Length > 0)
                : null;
            if (!DateOnly.TryParseExact(month, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var near))
            {
                return null;
            }

            var from = near.AddDays(-40).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var to = near.AddDays(40).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            using var days = await this.GetAsync($"eod/{symbol}", $"from={from}&to={to}", cancellationToken).ConfigureAwait(false);
            var first = days?.RootElement.ValueKind == JsonValueKind.Array
                ? days.RootElement.EnumerateArray().Select(row => Text(Property(row, "date"))).FirstOrDefault(date => date.Length > 0)
                : null;
            return DateOnly.TryParseExact(first, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : near;
        }

        private void Count(string endpoint)
        {
            lock (this.usage)
            {
                var (requests, calls) = this.usage.GetValueOrDefault(endpoint);
                this.usage[endpoint] = (requests + 1, calls + CallsFor(endpoint));
            }
        }

        /// <summary>
        /// One request, retried with backoff when the vendor is throttling or failing.  Null when the vendor has nothing
        /// (404).  A failure names the path, never the address (it carries the token).
        /// </summary>
        private async Task<JsonDocument?> GetAsync(string path, string query, CancellationToken cancellationToken)
        {
            var address = new Uri(this.options.EodhdAddress, $"{path}?fmt=json{(query.Length > 0 ? "&" + query : string.Empty)}&api_token={Uri.EscapeDataString(this.options.EodhdApiToken!)}");
            var endpoint = path.Split('/')[0];
            for (var attempt = 1; ; attempt++)
            {
                this.Count(endpoint);
                using var response = await this.httpClient.GetAsync(address, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.PaymentRequired)
                {
                    throw new InvalidOperationException($"EODHD refused {endpoint}: the day's API calls are used up (402).  They reset at 00:00 GMT (7 pm in New York).");
                }

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return null;
                }

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    throw new InvalidOperationException($"EODHD refused {path.Split('/')[0]}: the subscription doesn't include it (403).");
                }

                if (response.IsSuccessStatusCode)
                {
                    var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    await using (stream.ConfigureAwait(false))
                    {
                        return await JsonDocument.ParseAsync(stream, default, cancellationToken).ConfigureAwait(false);
                    }
                }

                var retry = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
                if (!retry || attempt == Attempts)
                {
                    throw new HttpRequestException($"EODHD {path}: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
                }

                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
