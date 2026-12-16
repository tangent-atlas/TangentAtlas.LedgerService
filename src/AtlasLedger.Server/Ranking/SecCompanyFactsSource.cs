// <copyright file="SecCompanyFactsSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Globalization;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The SEC's XBRL company facts (data.sec.gov, free, no key), one request per company, kept with the vendors' answers
    /// (<c>market.VendorAnswer</c>, source <see cref="StoreSource"/>) as the forward test keeps them (<c>forward/sec.py</c>),
    /// so a quality ranking can be rebuilt from exactly what the SEC said.  A kept answer serves a ranking day if it was asked
    /// for after that day: only facts filed by the day are used, and later filings don't change what was filed before.  A
    /// company the SEC has no facts for (404) is kept as the JSON <c>null</c>.
    /// </summary>
    public sealed class SecCompanyFactsSource
    {
        /// <summary>The source's name in the store of vendors' answers.</summary>
        public const string StoreSource = "SEC";

        /// <summary>The SEC's address for the XBRL API.</summary>
        public static readonly Uri Address = new("https://data.sec.gov/api/xbrl/");

        private const int Attempts = 6;

        private readonly HttpClient httpClient;

        private readonly Lock gate = new();

        private DateTime last = DateTime.MinValue;

        /// <summary>Initializes a new instance of the <see cref="SecCompanyFactsSource"/> class.</summary>
        /// <param name="httpClient">The client; its User-Agent must name us (<see cref="EdgarSharesSource.CreateHttpClient"/>).</param>
        public SecCompanyFactsSource(HttpClient httpClient)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        /// <summary>Gets or sets where the answers are kept and read first; null asks the SEC every time.</summary>
        public IVendorAnswerStore? Answers { get; set; }

        /// <summary>Gets or sets a value indicating whether only kept answers are read: a company not kept stops the run.</summary>
        public bool Offline { get; set; }

        /// <summary>Gets or sets the clock (tests).</summary>
        public TimeProvider Clock { get; set; } = TimeProvider.System;

        /// <summary>Gets the requests made to the SEC.</summary>
        public int Requests { get; private set; }

        /// <summary>Gets the answers served from the store.</summary>
        public int FromStore { get; private set; }

        /// <summary>The request for a company's facts, as it is kept: <c>companyfacts/CIK0000320193</c>.</summary>
        /// <param name="cik">The company's CIK, with or without leading zeros.</param>
        /// <returns>The request.</returns>
        public static string RequestFor(string cik)
        {
            ArgumentException.ThrowIfNullOrEmpty(cik);
            return string.Create(CultureInfo.InvariantCulture, $"companyfacts/CIK{long.Parse(cik, CultureInfo.InvariantCulture):D10}");
        }

        /// <summary>A company's profitability for a ranking day, from its company facts.</summary>
        /// <param name="cik">The company's CIK.</param>
        /// <param name="rankingDay">The ranking day: a kept answer asked for after it serves.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>Its profitability, or null when it can't be measured.</returns>
        public async Task<Profitability?> GetAsync(string cik, DateOnly rankingDay, CancellationToken cancellationToken)
        {
            var body = await this.GetBodyAsync(RequestFor(cik), rankingDay, cancellationToken).ConfigureAwait(false);
            using var document = JsonDocument.Parse(body);
            return Profitability.Read(document.RootElement);
        }

        private async Task<byte[]> GetBodyAsync(string request, DateOnly rankingDay, CancellationToken cancellationToken)
        {
            if (this.Answers is { } answers && await answers.LatestAsync(StoreSource, request, cancellationToken).ConfigureAwait(false) is { } kept
                && (this.Offline || DateOnly.FromDateTime(kept.FetchedAt) > rankingDay))
            {
                this.FromStore++;
                return kept.Body;
            }

            if (this.Offline)
            {
                throw new InvalidOperationException($"SEC {request}: not kept, and the run reads only kept answers.");
            }

            var body = await this.FetchAsync(request, cancellationToken).ConfigureAwait(false);
            if (this.Answers is { } store)
            {
                await store.SaveAsync(StoreSource, request, this.Clock.GetUtcNow().UtcDateTime, body, cancellationToken).ConfigureAwait(false);
            }

            return body;
        }

        /// <summary>One request, at most 8 a second (the SEC allows 10), retried when the SEC is throttling or failing.</summary>
        private async Task<byte[]> FetchAsync(string request, CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                TimeSpan wait;
                lock (this.gate)
                {
                    var now = DateTime.UtcNow;
                    var next = this.last + EdgarSharesSource.Interval > now ? this.last + EdgarSharesSource.Interval : now;
                    (this.last, wait) = (next, next - now);
                }

                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                }

                this.Requests++;
                using var response = await this.httpClient.GetAsync(new Uri(Address, request + ".json"), cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return "null"u8.ToArray();
                }

                if (response.IsSuccessStatusCode)
                {
                    return await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                }

                var retry = response.StatusCode is HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
                if (!retry || attempt == Attempts)
                {
                    throw new HttpRequestException($"SEC {request}: {(int)response.StatusCode} {response.ReasonPhrase}.", null, response.StatusCode);
                }

                await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt)), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
