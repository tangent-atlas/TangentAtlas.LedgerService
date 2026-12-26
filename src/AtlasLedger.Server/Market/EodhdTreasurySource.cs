// <copyright file="EodhdTreasurySource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Net.Http.Json;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Options;
    using TangentAtlas.Brokers;

    /// <summary>
    /// Market history from EODHD (closes, dividends and splits of US tickers) and the US Treasury (bill rates).  EODHD's
    /// <c>close</c> is the price as traded that day, which is what the books need; splits and dividends are applied as events.
    /// The latest days' closes are taken from its whole-exchange file, the one the Play Money broker settles at: a ticker's own
    /// history can differ from it for days (SPY by 14 cents on December 22, 2026), and an account must be valued at the
    /// closes its orders filled at.  Every close is put on the exchange's step, whole cents, as the broker does.
    /// </summary>
    public sealed class EodhdTreasurySource : IMarketHistorySource
    {
        /// <summary>How long today's whole-exchange file is kept before it is asked for again: it may not hold every ticker yet.</summary>
        private static readonly TimeSpan TodayKept = TimeSpan.FromMinutes(15);

        /// <summary>How long an earlier day's is.</summary>
        private static readonly TimeSpan EarlierKept = TimeSpan.FromHours(12);

        /// <summary>How long a failed or empty answer stands, so one outage isn't asked about once for every ticker.</summary>
        private static readonly TimeSpan NoAnswerKept = TimeSpan.FromMinutes(1);

        /// <summary>A few whole-exchange files at once: each holds every US security, so all of them at once would take much memory.</summary>
        private static readonly SemaphoreSlim ExchangeFiles = new(3, 3);

        private readonly Dictionary<DateOnly, (DateTimeOffset At, Task<Dictionary<string, decimal>> Closes)> exchangeDays = [];

        private readonly TimeProvider timeProvider;

        private readonly HttpClient httpClient;

        private readonly MarketHistoryOptions options;

        /// <summary>
        /// Initializes a new instance of the <see cref="EodhdTreasurySource"/> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client.</param>
        /// <param name="options">The options: the EODHD token and the addresses.</param>
        /// <param name="timeProvider">The clock.</param>
        public EodhdTreasurySource(HttpClient httpClient, IOptions<MarketHistoryOptions> options, TimeProvider timeProvider)
        {
            this.timeProvider = timeProvider;
            ArgumentNullException.ThrowIfNull(options);
            this.httpClient = httpClient;
            this.options = options.Value;
        }

        /// <summary>
        /// The vendor's name for a US ticker: a class letter after a hyphen, and the exchange code (BRK.B is BRK-B.US).
        /// </summary>
        /// <param name="ticker">The ticker.</param>
        /// <returns>EODHD's symbol.</returns>
        public static string VendorSymbol(string ticker)
        {
            ArgumentNullException.ThrowIfNull(ticker);
            return $"{ticker.Replace('.', '-')}.US";
        }

        /// <summary>
        /// Reads the Treasury's daily bill rates file: the 13-week coupon equivalent of each day, as a fraction.
        /// </summary>
        /// <param name="text">The file.</param>
        /// <returns>The rates.</returns>
        /// <exception cref="InvalidOperationException">The text isn't the file (no 13-week coupon equivalent column): an error
        /// page, or a changed layout.  Taken for a vendor failure, so what is stored is kept rather than replaced by nothing.</exception>
        public static IReadOnlyList<DailyRate> ReadTreasuryBillRates(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            using var reader = new StringReader(text);
            var header = (reader.ReadLine() ?? string.Empty).Split(',').Select(name => name.Trim('"', ' ')).ToList();
            var column = header.FindIndex(name => string.Equals(name, "13 WEEKS COUPON EQUIVALENT", StringComparison.OrdinalIgnoreCase));
            if (column < 0 && string.IsNullOrWhiteSpace(text))
            {
                return [];   // a new year's file before its first rate
            }

            if (column < 0)
            {
                var start = text.Length > 60 ? text[..60] : text;
                throw new InvalidOperationException($"The Treasury's bill rates file has no 13 WEEKS COUPON EQUIVALENT column; it begins \"{start.ReplaceLineEndings(" ")}\".");
            }

            var rates = new List<DailyRate>();
            while (reader.ReadLine() is { } line)
            {
                var parts = line.Split(',');
                if (parts.Length > column
                    && DateOnly.TryParseExact(parts[0].Trim('"'), "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                    && decimal.TryParse(parts[column].Trim('"'), NumberStyles.Number, CultureInfo.InvariantCulture, out var percent))
                {
                    rates.Add(new DailyRate(date, percent / 100m));
                }
            }

            return rates;
        }

        /// <summary>
        /// Reads EODHD's split text: new shares over old ("4.000000/1.000000").
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>The ratio, or 0 if it can't be read.</returns>
        public static decimal Ratio(string? text)
        {
            var parts = (text ?? string.Empty).Split('/');
            return parts.Length == 2 && decimal.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var shares) && decimal.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var per) && per > 0m ? shares / per : 0m;
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<DailyClose>> GetClosesAsync(string ticker, DateOnly from, DateOnly through, CancellationToken cancellationToken)
        {
            var rows = await this.GetEodhdAsync<EodRow>($"eod/{VendorSymbol(ticker)}", $"from={Day(from)}&to={Day(through)}", cancellationToken).ConfigureAwait(false);
            var closes = rows.Where(row => row.Close is > 0m).ToDictionary(row => DateOnly.Parse(row.Date, CultureInfo.InvariantCulture), row => BrokerPrice.AsTraded(row.Close!.Value));

            var today = Trading.TradingWindow.DayOf(this.timeProvider.GetUtcNow());
            var recent = today.AddDays(-StoredMarketHistorySource.RecentCloseDays);
            var code = ticker.Replace('.', '-');
            var days = new List<DateOnly>();
            for (var day = from > recent ? from : recent; day <= through && day <= today; day = day.AddDays(1))
            {
                if (MarketCalendar.IsMarketDay(day))
                {
                    days.Add(day);
                }
            }

            // The days' files are asked for together, not one after another.
            var exchanges = await Task.WhenAll(days.Select(day => this.ExchangeClosesAsync(day, today, cancellationToken))).ConfigureAwait(false);
            foreach (var (day, exchange) in days.Zip(exchanges))
            {
                if (exchange.TryGetValue(code, out var close))
                {
                    closes[day] = close;
                }
                else if (day == today && exchange.Count == 0)
                {
                    closes.Remove(day);   // the day's official closes aren't out: asked for again later
                }
            }

            return closes.OrderBy(pair => pair.Key).Select(pair => new DailyClose(pair.Key, pair.Value)).ToArray();
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<CashDividend>> GetDividendsAsync(string ticker, DateOnly from, CancellationToken cancellationToken)
        {
            var rows = await this.GetEodhdAsync<DividendRow>($"div/{VendorSymbol(ticker)}", $"from={Day(from)}", cancellationToken).ConfigureAwait(false);
            return rows
                .Where(row => (row.UnadjustedValue ?? row.Value) is > 0m)
                .Select(row => new CashDividend(
                    DateOnly.Parse(row.Date, CultureInfo.InvariantCulture),
                    DateOnly.TryParse(row.PaymentDate, CultureInfo.InvariantCulture, out var paid) ? paid : null,
                    (row.UnadjustedValue ?? row.Value)!.Value,
                    string.IsNullOrEmpty(row.Currency) ? "USD" : row.Currency))
                .ToArray();
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<StockSplit>> GetSplitsAsync(string ticker, DateOnly from, CancellationToken cancellationToken)
        {
            var rows = await this.GetEodhdAsync<SplitRow>($"splits/{VendorSymbol(ticker)}", $"from={Day(from)}", cancellationToken).ConfigureAwait(false);
            return rows.Select(row => new StockSplit(DateOnly.Parse(row.Date, CultureInfo.InvariantCulture), Ratio(row.Split))).Where(split => split.Ratio > 0m).ToArray();
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<DailyRate>> GetRatesAsync(string code, DateOnly from, CancellationToken cancellationToken)
        {
            // The Treasury's daily bill rates, a year to a file: Date (MM/dd/yyyy) and, per maturity, the bank discount and the
            // coupon equivalent, in percent.  The coupon equivalent is the investment yield, the annual return of holding the bill.
            if (code != MarketHistoryOptions.RiskFreeRate)
            {
                throw new InvalidOperationException($"Rate {code} isn't one the Treasury publishes here.");
            }

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var years = await Task.WhenAll(Enumerable.Range(from.Year, Math.Max(0, today.Year - from.Year + 1)).Select(YearAsync)).ConfigureAwait(false);
            return years.SelectMany(rates => rates).Where(rate => rate.Date >= from).OrderBy(rate => rate.Date).ToArray();

            async Task<IReadOnlyList<DailyRate>> YearAsync(int year)
            {
                var address = new Uri(this.options.TreasuryAddress, $"resource-center/data-chart-center/interest-rates/daily-treasury-rates.csv/{year}/all?type=daily_treasury_bill_rates&field_tdr_date_value={year}&page&_format=csv");
                using var response = await this.httpClient.GetAsync(address, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"Treasury bill rates {year}: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
                }

                var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return ReadTreasuryBillRates(text);
            }
        }

        private static string Day(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        private async Task<IReadOnlyList<T>> GetEodhdAsync<T>(string path, string query, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(this.options.EodhdApiToken))
            {
                throw new InvalidOperationException("MarketHistory:EodhdApiToken is not set.");
            }

            var address = new Uri(this.options.EodhdAddress, $"{path}?{query}&fmt=json&api_token={Uri.EscapeDataString(this.options.EodhdApiToken)}");
            using var response = await this.httpClient.GetAsync(address, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // The address carries the token: say which request failed without it.
                throw new HttpRequestException($"EODHD {path}: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
            }

            return await response.Content.ReadFromJsonAsync<List<T>>(cancellationToken).ConfigureAwait(false) ?? [];
        }

        /// <summary>Every US security's close on a day, from the vendor's whole-exchange file: one request for all the tickers.</summary>
        private Task<Dictionary<string, decimal>> ExchangeClosesAsync(DateOnly day, DateOnly today, CancellationToken cancellationToken)
        {
            lock (this.exchangeDays)
            {
                var now = this.timeProvider.GetUtcNow();
                if (this.exchangeDays.TryGetValue(day, out var held) && now - held.At < KeptFor(held.Closes, day == today))
                {
                    return held.Closes.WaitAsync(cancellationToken);
                }

                foreach (var old in this.exchangeDays.Keys.Where(key => key < today.AddDays(-StoredMarketHistorySource.RecentCloseDays)).ToArray())
                {
                    this.exchangeDays.Remove(old);
                }

                // Shared by whoever asks meanwhile, so no one caller's cancellation ends it; the client's timeout does.
                var closes = FetchAsync();
                this.exchangeDays[day] = (now, closes);
                return closes.WaitAsync(cancellationToken);
            }

            static TimeSpan KeptFor(Task<Dictionary<string, decimal>> closes, bool isToday) =>
                closes.IsFaulted || closes.IsCanceled || (closes.IsCompletedSuccessfully && closes.Result.Count == 0) ? NoAnswerKept : isToday ? TodayKept : EarlierKept;

            async Task<Dictionary<string, decimal>> FetchAsync()
            {
                await ExchangeFiles.WaitAsync(CancellationToken.None).ConfigureAwait(false);
                try
                {
                    var rows = await this.GetEodhdAsync<ExchangeRow>("eod-bulk-last-day/US", $"date={Day(day)}", CancellationToken.None).ConfigureAwait(false);
                    var closes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
                    foreach (var row in rows)
                    {
                        // One security's unreadable row is skipped, not the file.
                        if (row.Code is { } code && row.Date == Day(day) && row.Close is { ValueKind: JsonValueKind.Number } number && number.TryGetDecimal(out var close) && close > 0m)
                        {
                            closes[code] = BrokerPrice.AsTraded(close);
                        }
                    }

                    return closes;
                }
                finally
                {
                    ExchangeFiles.Release();
                }
            }
        }

        private sealed record ExchangeRow(
            [property: JsonPropertyName("code")] string? Code,
            [property: JsonPropertyName("date")] string? Date,
            [property: JsonPropertyName("close")] JsonElement? Close);

        private sealed record EodRow([property: JsonPropertyName("date")] string Date, [property: JsonPropertyName("close")] decimal? Close);

        private sealed record DividendRow(
            [property: JsonPropertyName("date")] string Date,
            [property: JsonPropertyName("paymentDate")] string? PaymentDate,
            [property: JsonPropertyName("value")] decimal? Value,
            [property: JsonPropertyName("unadjustedValue")] decimal? UnadjustedValue,
            [property: JsonPropertyName("currency")] string? Currency);

        private sealed record SplitRow([property: JsonPropertyName("date")] string Date, [property: JsonPropertyName("split")] string? Split);
    }
}
