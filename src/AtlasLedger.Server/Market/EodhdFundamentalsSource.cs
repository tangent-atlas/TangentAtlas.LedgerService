// <copyright file="EodhdFundamentalsSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Globalization;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// A security's fundamentals from EODHD: one fundamentals request (General, Highlights, SharesStats and Technicals; 10
    /// API calls) and one earnings-calendar request (1 call) for the next report's day.  Only figures the vendor reports are
    /// read: its estimates, target prices and ratings are left out (no predictions).  The token goes in each address and
    /// never into a message.
    /// </summary>
    public sealed class EodhdFundamentalsSource : IFundamentalsSource
    {
        /// <summary>How far ahead the earnings calendar is read for the next report.</summary>
        public static readonly TimeSpan EarningsAhead = TimeSpan.FromDays(120);

        private readonly HttpClient httpClient;

        private readonly MarketHistoryOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="EodhdFundamentalsSource"/> class.
        /// </summary>
        /// <param name="httpClient">The client.</param>
        /// <param name="options">The vendor's address and token (the market history's).</param>
        public EodhdFundamentalsSource(HttpClient httpClient, IOptions<MarketHistoryOptions> options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            this.options = options.Value;
        }

        /// <summary>Gets or sets the clock (tests).</summary>
        public TimeProvider Clock { get; set; } = TimeProvider.System;

        /// <summary>
        /// Reads the vendor's answers into the fundamentals, defensively (the vendor sends "NA", zero, lists or nothing).
        /// </summary>
        /// <param name="ticker">The ticker.</param>
        /// <param name="fundamentals">The fundamentals answer.</param>
        /// <param name="earnings">The earnings calendar's answer; default for none.</param>
        /// <param name="today">Today in New York: the next report is on or after it.</param>
        /// <param name="fetchedAt">When the vendor was asked.</param>
        /// <returns>The fundamentals.</returns>
        public static SecurityFundamentalsDto Read(string ticker, JsonElement fundamentals, JsonElement earnings, DateOnly today, DateTimeOffset fetchedAt)
        {
            var general = Property(fundamentals, "General");
            var highlights = Property(fundamentals, "Highlights");
            var technicals = Property(fundamentals, "Technicals");
            var address = Property(general, "AddressData");
            var place = new[] { Text(Property(address, "City")), Text(Property(address, "State")), Text(Property(address, "Country")) }
                .Where(part => part.Length > 0)
                .ToArray();
            var reports = Property(earnings, "earnings");
            DateOnly? next = reports.ValueKind == JsonValueKind.Array
                ? reports.EnumerateArray()
                    .Select(report => Day(Text(Property(report, "report_date"))))
                    .Where(day => day >= today)
                    .OrderBy(day => day)
                    .FirstOrDefault()
                : null;
            return new SecurityFundamentalsDto(
                ticker,
                Words(Text(Property(general, "CurrencyCode"))),
                Words(Text(Property(general, "Sector"))),
                Words(Text(Property(general, "Industry"))),
                place.Length == 0 ? null : string.Join(", ", place),
                Positive(Property(highlights, "MarketCapitalization")),
                Positive(Property(Property(fundamentals, "SharesStats"), "SharesOutstanding")),
                Positive(Property(highlights, "PERatio")),
                Number(Property(highlights, "DividendYield")) is { } yield && yield >= 0m ? yield : null,
                Positive(Property(technicals, "52WeekLow")),
                Positive(Property(technicals, "52WeekHigh")),
                next,
                fetchedAt);
        }

        /// <inheritdoc/>
        public async Task<SecurityFundamentalsDto?> GetAsync(string ticker, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ticker);
            var symbol = Uri.EscapeDataString(ticker.Trim().ToUpperInvariant() + ".US");
            using var fundamentals = await this.FetchAsync($"fundamentals/{symbol}", "filter=General,Highlights,SharesStats,Technicals", cancellationToken).ConfigureAwait(false);
            if (fundamentals is null || fundamentals.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var now = this.Clock.GetUtcNow();
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(now, "America/New_York").DateTime);
            var from = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var to = today.AddDays(EarningsAhead.Days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            using var earnings = await this.FetchAsync("calendar/earnings", $"symbols={symbol}&from={from}&to={to}", cancellationToken).ConfigureAwait(false);
            return Read(ticker.Trim().ToUpperInvariant(), fundamentals.RootElement, earnings?.RootElement ?? default, today, now);
        }

        private static JsonElement Property(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

        private static string Text(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.String => element.GetString()?.Trim() ?? string.Empty,
            JsonValueKind.Number => element.GetRawText(),
            _ => string.Empty,
        };

        private static string? Words(string text) => text.Length == 0 || text.Equals("NA", StringComparison.OrdinalIgnoreCase) ? null : text;

        private static decimal? Number(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Number when element.TryGetDecimal(out var value) => value,
            JsonValueKind.String when decimal.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) => value,
            _ => null,
        };

        /// <summary>A figure that is only meaningful above zero (a vendor's 0 means it has none).</summary>
        private static decimal? Positive(JsonElement element) => Number(element) is { } value && value > 0m ? value : null;

        private static DateOnly? Day(string text) =>
            DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

        /// <summary>One request; null when the vendor has nothing (404).  A failure names the path, never the address.</summary>
        private async Task<JsonDocument?> FetchAsync(string path, string query, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(this.options.EodhdApiToken))
            {
                throw new InvalidOperationException("MarketHistory:EodhdApiToken is not set.");
            }

            var address = new Uri(this.options.EodhdAddress, $"{path}?fmt=json&{query}&api_token={Uri.EscapeDataString(this.options.EodhdApiToken)}");
            var endpoint = path.Split('/')[0];
            using var response = await this.httpClient.GetAsync(address, cancellationToken).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.NotFound:
                    return null;
                case HttpStatusCode.Forbidden:
                    throw new InvalidOperationException($"EODHD refused {endpoint}: the subscription doesn't include it (403).");
                case HttpStatusCode.PaymentRequired:
                    throw new InvalidOperationException($"EODHD refused {endpoint}: the day's API calls are used up (402).");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"EODHD {endpoint}: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
            }

            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind == JsonValueKind.Null || (document.RootElement.ValueKind == JsonValueKind.Array && document.RootElement.GetArrayLength() == 0))
            {
                document.Dispose();
                return null;
            }

            return document;
        }
    }
}
