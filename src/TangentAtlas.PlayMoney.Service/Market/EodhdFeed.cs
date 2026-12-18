// <copyright file="EodhdFeed.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The Brokerage's EODHD requests.  The token is given by the caller, who reads it from the environment; it is never logged
    /// (an error names the request's path, never its address).
    /// </summary>
    /// <param name="http">A client whose base address is EODHD's.</param>
    /// <param name="token">The token.</param>
    public sealed class EodhdFeed(HttpClient http, string token)
    {
        /// <summary>The bulk requests name every US venue "US".</summary>
        private const string Country = "US";

        /// <summary>Gets the securities on every US exchange: common stock, and funds if asked.</summary>
        /// <param name="includeFunds">Whether to include exchange-traded funds.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The listings.</returns>
        public async Task<IReadOnlyList<EodhdListing>> GetListingsAsync(bool includeFunds, CancellationToken cancellationToken)
        {
            var listings = new List<EodhdListing>(EodhdParser.ParseListings(await this.GetAsync($"api/exchange-symbol-list/{Country}?fmt=json&type=common_stock", cancellationToken)));
            if (includeFunds)
            {
                listings.AddRange(EodhdParser.ParseListings(await this.GetAsync($"api/exchange-symbol-list/{Country}?fmt=json&type=etf", cancellationToken)));
            }

            return listings;
        }

        /// <summary>Gets every US close on a day (a day without trading answers with the day before; rows carry their day).</summary>
        /// <param name="day">The day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The closes.</returns>
        public async Task<IReadOnlyList<EodhdClose>> GetClosesAsync(DateOnly day, CancellationToken cancellationToken) =>
            EodhdParser.ParseBulkCloses(await this.GetAsync($"api/eod-bulk-last-day/{Country}?date={day:yyyy-MM-dd}&fmt=json", cancellationToken));

        /// <summary>Gets every US dividend going ex on a day.</summary>
        /// <param name="day">The day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The dividends.</returns>
        public async Task<IReadOnlyList<EodhdEvent>> GetDividendsAsync(DateOnly day, CancellationToken cancellationToken) =>
            EodhdParser.ParseBulkDividends(await this.GetAsync($"api/eod-bulk-last-day/{Country}?type=dividends&date={day:yyyy-MM-dd}&fmt=json", cancellationToken));

        /// <summary>Gets every US split going ex on a day.</summary>
        /// <param name="day">The day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The splits.</returns>
        public async Task<IReadOnlyList<EodhdEvent>> GetSplitsAsync(DateOnly day, CancellationToken cancellationToken) =>
            EodhdParser.ParseBulkSplits(await this.GetAsync($"api/eod-bulk-last-day/{Country}?type=splits&date={day:yyyy-MM-dd}&fmt=json", cancellationToken));

        /// <summary>
        /// Gets every US security's delayed price in one request (100 calls of the day's allowance, however many it answers with).
        /// EODHD wants a security in the address all the same; <c>ex</c> is what asks for the whole exchange.
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The prices, and the time they are from.</returns>
        public async Task<EodhdDelayedPrices> GetDelayedPricesAsync(CancellationToken cancellationToken) =>
            EodhdParser.ParseDelayed(await this.GetAsync($"api/real-time/SPY.{Country}?ex={Country}&fmt=json", cancellationToken));

        private async Task<string> GetAsync(string path, CancellationToken cancellationToken)
        {
            using var response = await http.GetAsync(new Uri($"{path}&api_token={Uri.EscapeDataString(token)}", UriKind.Relative), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var shown = path.Split('?')[0];
                throw new HttpRequestException($"EODHD answered {(int)response.StatusCode} to {shown}.", null, response.StatusCode);
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
    }
}
