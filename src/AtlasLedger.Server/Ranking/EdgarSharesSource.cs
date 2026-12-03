// <copyright file="EdgarSharesSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Reads companies' share counts from SEC EDGAR's XBRL API (<c>data.sec.gov</c>; free, no key).  The API gives only
    /// counts stated for the company as a whole, not class by class, so a company stating its cover count class by class
    /// (Alphabet, Meta, Visa, Berkshire) has none there; for it, the next source that has counts since a day is used, in
    /// order (<see cref="Concepts"/>): the cover count (<c>dei:EntityCommonStockSharesOutstanding</c>), the balance sheet's
    /// count at the quarter end (<c>us-gaap:CommonStockSharesOutstanding</c>), the quarter's average count behind earnings
    /// per share (<c>us-gaap:WeightedAverageNumberOfSharesOutstandingBasic</c>, three-month periods only).  The SEC asks
    /// every caller to name itself in the User-Agent and to stay under 10 requests a second: requests here are one at a
    /// time, at least <see cref="Interval"/> apart.
    /// </summary>
    public sealed class EdgarSharesSource
    {
        /// <summary>Who we are, as the SEC asks: a name and a contact address.</summary>
        public const string UserAgent = "Tangent Atlas donald.airey@tangentatlas.com";

        /// <summary>The least time between requests: 8 a second, under the SEC's 10.</summary>
        public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(125);

        /// <summary>The sources, in the order tried: the API's path, and what a count from it is called.</summary>
        private static readonly (string Path, string Label, bool Quarterly)[] Concepts =
        [
            ("dei/EntityCommonStockSharesOutstanding", "cover", false),
            ("us-gaap/CommonStockSharesOutstanding", "balance sheet", false),
            ("us-gaap/WeightedAverageNumberOfSharesOutstandingBasic", "quarter's average", true),
        ];

        private readonly HttpClient httpClient;

        private DateTime last = DateTime.MinValue;

        /// <summary>
        /// Initializes a new instance of the <see cref="EdgarSharesSource"/> class.
        /// </summary>
        /// <param name="httpClient">The client; its User-Agent must name us (<see cref="UserAgent"/>).</param>
        public EdgarSharesSource(HttpClient httpClient)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        /// <summary>Gets the number of requests made.</summary>
        public int Requests { get; private set; }

        /// <summary>
        /// A client for EDGAR: answers decompressed, a minute's timeout, and the User-Agent the SEC asks for, a name and an
        /// email.  .NET's User-Agent parser accepts only product tokens and rejects an email (December 2: the first run
        /// stopped there), so the header is set as given.
        /// </summary>
        /// <returns>The client; the caller disposes it.</returns>
        public static HttpClient CreateHttpClient()
        {
#pragma warning disable CA2000 // the client owns the handler and disposes it with itself
            var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All }, disposeHandler: true) { Timeout = TimeSpan.FromSeconds(60) };
#pragma warning restore CA2000
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", UserAgent);
            return client;
        }

        /// <summary>Reads EDGAR's answer for one of a company's counts: each filing's counts as of each day.</summary>
        /// <param name="json">The answer of <c>companyconcept/CIK…/{taxonomy}/{concept}.json</c>.</param>
        /// <param name="label">What the counts are called, after the form ("cover": "10-Q cover").</param>
        /// <param name="quarterly">Whether to keep only counts over a quarter (an average over three months).</param>
        /// <returns>The counts, oldest first.</returns>
        public static IReadOnlyList<EdgarCoverCount> Parse(Stream json, string label = "cover", bool quarterly = false)
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("units", out var units) || !units.TryGetProperty("shares", out var shares))
            {
                return [];
            }

            return
            [
                .. shares.EnumerateArray()
                    .Where(fact => !quarterly || (fact.TryGetProperty("start", out var start)
                        && DateOnly.Parse(fact.GetProperty("end").GetString()!, CultureInfo.InvariantCulture).DayNumber - DateOnly.Parse(start.GetString()!, CultureInfo.InvariantCulture).DayNumber is >= 80 and <= 100))
                    .Select(fact => (
                        Accession: fact.GetProperty("accn").GetString() ?? string.Empty,
                        AsOf: DateOnly.Parse(fact.GetProperty("end").GetString()!, CultureInfo.InvariantCulture),
                        Filed: DateOnly.Parse(fact.GetProperty("filed").GetString()!, CultureInfo.InvariantCulture),
                        Form: $"{(fact.TryGetProperty("form", out var form) ? form.GetString() : null) ?? "filing"} {label}",
                        Value: fact.GetProperty("val").GetDecimal()))
                    .GroupBy(fact => (fact.Accession, fact.AsOf))
                    .Select(filing => new EdgarCoverCount(filing.Key.AsOf, filing.First().Filed, filing.First().Form, [.. filing.Select(fact => fact.Value)]))
                    .OrderBy(count => count.AsOf)
                    .ThenBy(count => count.Filed),
            ];
        }

        /// <summary>A company's counts from the first source with a count since a day.</summary>
        /// <param name="cik">Its CIK, without leading zeros.</param>
        /// <param name="since">The first day a count must reach.</param>
        /// <param name="cancellationToken">Cancels the requests.</param>
        /// <returns>Its counts, oldest first; none if no source has any since the day.</returns>
        public async Task<IReadOnlyList<EdgarCoverCount>> GetCountsAsync(string cik, DateOnly since, CancellationToken cancellationToken)
        {
            ArgumentException.ThrowIfNullOrEmpty(cik);
            foreach (var (path, label, quarterly) in Concepts)
            {
                var counts = await this.GetAsync(cik, path, label, quarterly, cancellationToken).ConfigureAwait(false);
                if (counts.Any(count => count.AsOf >= since))
                {
                    return counts;
                }
            }

            return [];
        }

        private async Task<IReadOnlyList<EdgarCoverCount>> GetAsync(string cik, string path, string label, bool quarterly, CancellationToken cancellationToken)
        {
            var wait = this.last + Interval - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
            }

            this.last = DateTime.UtcNow;
            this.Requests++;
            var padded = long.Parse(cik, CultureInfo.InvariantCulture).ToString("D10", CultureInfo.InvariantCulture);
            using var response = await this.httpClient.GetAsync(new Uri($"https://data.sec.gov/api/xbrl/companyconcept/CIK{padded}/{path}.json"), cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            {
                return [];
            }

            response.EnsureSuccessStatusCode();
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                return Parse(stream, label, quarterly);
            }
        }
    }
}
