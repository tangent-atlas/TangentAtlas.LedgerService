// <copyright file="EodhdSecurityListSource.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Net.Http;
    using System.Net.Http.Json;
    using System.Text.Json.Serialization;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.Extensions.Options;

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
}
