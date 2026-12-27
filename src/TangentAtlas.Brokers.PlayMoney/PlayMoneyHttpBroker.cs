// <copyright file="PlayMoneyHttpBroker.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.PlayMoney
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using TangentAtlas.PlayMoney.Wire;

    /// <summary>
    /// The Play Money Brokerage's adapter: <see cref="IBroker"/> and <see cref="IPlayMoneyAccounts"/> over the Brokerage's HTTP
    /// API.  Its two layers are the wire records (<c>TangentAtlas.PlayMoney.Wire</c>, the API as it is sent) and
    /// <see cref="WireMap"/>, the one place the Brokerage's words meet ours.  Every failure is translated into the four kinds.
    /// </summary>
    public sealed class PlayMoneyHttpBroker : IBroker, IPlayMoneyAccounts
    {
        private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;
        private readonly HttpClient http;
        private readonly string? operatorKey;

        /// <summary>Initializes a new instance of the <see cref="PlayMoneyHttpBroker"/> class.</summary>
        /// <param name="http">A client whose base address is the Brokerage's.</param>
        /// <param name="limits">The Brokerage's limits, from <see cref="GetLimitsAsync"/>.</param>
        /// <param name="operatorKey">The key customers are opened with; null for an adapter that may not open them.</param>
        public PlayMoneyHttpBroker(HttpClient http, BrokerLimits limits, string? operatorKey)
        {
            ArgumentNullException.ThrowIfNull(http);
            ArgumentNullException.ThrowIfNull(limits);
            this.http = http;
            this.Limits = limits;
            this.operatorKey = operatorKey;
        }

        /// <inheritdoc/>
        public BrokerLimits Limits { get; }

        /// <summary>Asks the Brokerage for its limits.</summary>
        /// <param name="http">A client whose base address is the Brokerage's.</param>
        /// <param name="cancellationToken">Cancels the call.</param>
        /// <returns>The limits.</returns>
        public static async Task<BrokerLimits> GetLimitsAsync(HttpClient http, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(http);
            var wire = await SendAsync<WireLimits>(http, HttpMethod.Get, "v1/limits", null, null, null, cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<BrokerConnection> OpenCustomerAsync(string customerKey, CancellationToken cancellationToken)
        {
            var wire = await SendAsync<WireConnection>(this.http, HttpMethod.Post, "v1/play/customers", null, new WireCustomerRequest(customerKey), this.operatorKey, cancellationToken).ConfigureAwait(false);
            return new BrokerConnection(wire.CustomerId, wire.Token);
        }

        /// <inheritdoc/>
        public async Task<BrokerAccount> OpenAccountAsync(BrokerConnection connection, BrokerAccountId account, string name, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(account);
            var wire = await this.SendAsync<WireAccount>(HttpMethod.Post, "v1/play/accounts", connection, new WireAccountRequest(account.Number, name), cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<BrokerAccount> SetMarginAsync(BrokerConnection connection, BrokerAccountId account, bool isMargin, decimal marginLimit, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WireAccount>(HttpMethod.Put, Path(account, "margin", "play/"), connection, new WireMarginRequest(isMargin, marginLimit), cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<BrokerTransaction> MoveCashAsync(BrokerConnection connection, BrokerAccountId account, string requestKey, decimal amount, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WireTransaction>(HttpMethod.Post, Path(account, "cash", "play/"), connection, new WireCashRequest(requestKey, amount), cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<BrokerTransaction> MoveSharesAsync(BrokerConnection connection, BrokerAccountId account, string requestKey, string securityId, decimal quantity, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WireTransaction>(HttpMethod.Post, Path(account, "shares", "play/"), connection, new WireSharesRequest(requestKey, securityId, quantity), cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BrokerTransaction>> MoveAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerTransfer> transfers, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(transfers);
            var body = transfers.Select(transfer => new WireTransfer(transfer.RequestKey, transfer.SecurityId, transfer.Quantity)).ToList();
            var wire = await this.SendAsync<List<WireTransaction>>(HttpMethod.Post, Path(account, "transfers", "play/"), connection, body, cancellationToken).ConfigureAwait(false);
            return wire.Select(WireMap.Of).ToList();
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BrokerAccount>> GetAccountsAsync(BrokerConnection connection, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<List<WireAccount>>(HttpMethod.Get, "v1/accounts", connection, null, cancellationToken).ConfigureAwait(false);
            return wire.Select(WireMap.Of).ToList();
        }

        /// <inheritdoc/>
        public async Task<BrokerAccountState> GetAccountStateAsync(BrokerConnection connection, BrokerAccountId account, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WireAccountState>(HttpMethod.Get, Path(account, null), connection, null, cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<BrokerPage<BrokerTransaction>> GetTransactionsAsync(BrokerConnection connection, BrokerAccountId account, BrokerDateRange range, string? pageToken, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WirePage<WireTransaction>>(HttpMethod.Get, Path(account, "transactions") + Query(range, pageToken), connection, null, cancellationToken).ConfigureAwait(false);
            return new BrokerPage<BrokerTransaction>(wire.Items.Select(WireMap.Of).ToList(), wire.NextPageToken);
        }

        /// <inheritdoc/>
        public async Task<BrokerPage<BrokerOrder>> GetOrdersAsync(BrokerConnection connection, BrokerAccountId account, BrokerDateRange range, string? pageToken, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WirePage<WireOrder>>(HttpMethod.Get, Path(account, "orders") + Query(range, pageToken), connection, null, cancellationToken).ConfigureAwait(false);
            return new BrokerPage<BrokerOrder>(wire.Items.Select(WireMap.Of).ToList(), wire.NextPageToken);
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BrokerPreview>> PreviewAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerOrderRequest> orders, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(orders);
            var wire = await this.SendAsync<List<WirePreview>>(HttpMethod.Post, Path(account, "previews"), connection, orders.Select(WireMap.Of).ToList(), cancellationToken).ConfigureAwait(false);
            return wire.Select(WireMap.Of).ToList();
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BrokerPlacement>> PlaceAsync(BrokerConnection connection, BrokerAccountId account, IReadOnlyList<BrokerPreview> approved, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(approved);
            var wire = await this.SendAsync<List<WirePlacement>>(HttpMethod.Post, Path(account, "orders"), connection, approved.Select(WireMap.Of).ToList(), cancellationToken).ConfigureAwait(false);
            return wire.Select(WireMap.Of).ToList();
        }

        /// <inheritdoc/>
        public async Task<BrokerCancellation> CancelAsync(BrokerConnection connection, BrokerAccountId account, string orderId, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<WireCancellation>(HttpMethod.Delete, Path(account, "orders/" + Uri.EscapeDataString(orderId)), connection, null, cancellationToken).ConfigureAwait(false);
            return WireMap.Of(wire);
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BrokerSecurity>> FindSecuritiesAsync(BrokerConnection connection, string search, CancellationToken cancellationToken)
        {
            var wire = await this.SendAsync<List<WireSecurity>>(HttpMethod.Get, "v1/securities?search=" + Uri.EscapeDataString(search ?? string.Empty), connection, null, cancellationToken).ConfigureAwait(false);
            return wire.Select(WireMap.Of).ToList();
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyList<BrokerQuote>> GetQuotesAsync(BrokerConnection connection, IReadOnlyCollection<string> securityIds, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(securityIds);
            var ids = string.Join(',', securityIds.Select(Uri.EscapeDataString));
            var wire = await this.SendAsync<List<WireQuote>>(HttpMethod.Get, "v1/quotes?ids=" + ids, connection, null, cancellationToken).ConfigureAwait(false);
            return wire.Select(WireMap.Of).ToList();
        }

        private static string Path(BrokerAccountId account, string? rest, string prefix = "")
        {
            ArgumentNullException.ThrowIfNull(account);
            var path = $"v1/{prefix}accounts/{Uri.EscapeDataString(account.Number)}";
            return rest is null ? path : $"{path}/{rest}";
        }

        private static string Query(BrokerDateRange range, string? pageToken)
        {
            ArgumentNullException.ThrowIfNull(range);
            var query = $"?from={WireNames.Of(range.From)}&to={WireNames.Of(range.To)}";
            return pageToken is null ? query : $"{query}&pageToken={Uri.EscapeDataString(pageToken)}";
        }

        /// <summary>Sends a request and reads its answer, translating every failure into one of the four kinds.</summary>
        private static async Task<T> SendAsync<T>(HttpClient http, HttpMethod method, string path, BrokerConnection? connection, object? body, string? operatorKey, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(method, path);
            if (connection is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", $"{connection.CustomerId}:{connection.Credential}");
            }

            if (operatorKey is not null)
            {
                request.Headers.Add(WireNames.OperatorKeyHeader, operatorKey);
            }

            if (body is not null)
            {
                request.Content = JsonContent.Create(body, body.GetType(), options: Json);
            }

            HttpResponseMessage response;
            try
            {
                response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception) when (exception.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError)
            {
                // No connection was made, so the request never arrived: the Brokerage isn't there yet (or now).  Try again later.
                throw new BrokerException(new BrokerFailure(BrokerFailureKind.TryLater, "The Brokerage can't be reached: " + exception.Message), exception);
            }
            catch (HttpRequestException exception)
            {
                throw Lost(exception);
            }
            catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw Lost(exception);
            }

            using (response)
            {
                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false)
                            ?? throw new BrokerException(new BrokerFailure(BrokerFailureKind.Unknown, "The Brokerage answered with nothing."));
                    }
                    catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException)
                    {
                        throw Lost(exception);
                    }
                }

                throw await FailureAsync(response, cancellationToken).ConfigureAwait(false);
            }
        }

        private static BrokerException Lost(Exception exception) =>
            new(new BrokerFailure(BrokerFailureKind.Unknown, "The answer was lost: " + exception.Message), exception);

        private static async Task<BrokerException> FailureAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            WireError? error = null;
            try
            {
                error = await response.Content.ReadFromJsonAsync<WireError>(Json, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or NotSupportedException)
            {
                // A refusal without a readable body is still a refusal of its status's kind.
            }

            var reason = error?.Reason ?? $"The Brokerage answered {(int)response.StatusCode} {response.ReasonPhrase}.";
            var retryAfter = response.Headers.RetryAfter?.Delta
                ?? (error?.RetryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null);
            var kind = response.StatusCode switch
            {
                HttpStatusCode.Unauthorized => BrokerFailureKind.NeedsSignIn,
                HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable => BrokerFailureKind.TryLater,
                >= HttpStatusCode.InternalServerError => BrokerFailureKind.Unknown,
                _ => BrokerFailureKind.Refused,
            };
            return new BrokerException(new BrokerFailure(kind, reason, kind == BrokerFailureKind.TryLater ? retryAfter : null));
        }

        private Task<T> SendAsync<T>(HttpMethod method, string path, BrokerConnection connection, object? body, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(connection);
            return SendAsync<T>(this.http, method, path, connection, body, null, cancellationToken);
        }
    }
}
