// <copyright file="LedgerApiClient.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Net.Http.Headers;
    using System.Net.Http.Json;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Client.Scripts;
    using AtlasLedger.Model;

    /// <summary>
    /// Calls the ledger server's API with the generated DTOs.  Every request carries the model's version and fingerprint,
    /// so a server built from a different model refuses it (426) instead of misreading it.
    /// </summary>
    /// <remarks>
    /// Written by hand for now; Bellerophon will generate the typed client from the model, and this class shows its shape.
    /// Routes follow the generated controllers: <c>v1/tenants/{tenantId}/{table}</c>, then the key's columns in order.
    /// </remarks>
    public sealed class LedgerApiClient
    {
        /// <summary>
        /// The server's default limit on a batch's size (<c>Batch:MaximumOperations</c>).
        /// </summary>
        public const int DefaultMaximumBatchOperations = 10_000;

        private const string ServicesPath = "v1/system/services";

        private readonly HttpClient httpClient;

        private readonly string? caller;

        private readonly Func<CancellationToken, Task<string>>? accessToken;

        /// <summary>
        /// Initializes a new instance of the <see cref="LedgerApiClient"/> class.
        /// </summary>
        /// <param name="httpClient">The HTTP client, with the server's address as its base address.</param>
        /// <param name="caller">The development caller to sign in as (see <see cref="DevelopmentCallers"/>), or null.</param>
        /// <param name="accessToken">Gets a bearer token for each request (see <see cref="ToolSignIn"/> and <see cref="PersonSignIn"/>), or null.  With neither
        /// a caller nor a token source, the client calls anonymously.</param>
        public LedgerApiClient(HttpClient httpClient, string? caller, Func<CancellationToken, Task<string>>? accessToken = null)
        {
            this.httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
            this.caller = caller;
            this.accessToken = accessToken;
        }

        /// <summary>
        /// Gets the JSON settings the server uses: camel-case names, enums as strings.
        /// </summary>
        public static JsonSerializerOptions SerializerOptions { get; } = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

        /// <summary>
        /// Gets the caller this client signs in as.
        /// </summary>
        public string? Caller => this.caller;

        /// <summary>
        /// Waits until the server answers its health check, so the client can start before the server.
        /// </summary>
        /// <param name="timeout">How long to wait.</param>
        /// <param name="cancellationToken">Cancels the wait.</param>
        /// <returns>A task that completes when the server is ready.</returns>
        /// <exception cref="TimeoutException">The server did not answer in time.</exception>
        public async Task WaitUntilReadyAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            var deadline = DateTimeOffset.UtcNow + timeout;
            while (true)
            {
                try
                {
                    using var response = await this.httpClient.GetAsync("health", cancellationToken).ConfigureAwait(false);
                    if (response.IsSuccessStatusCode)
                    {
                        return;
                    }
                }
                catch (HttpRequestException) when (DateTimeOffset.UtcNow < deadline)
                {
                }

                if (DateTimeOffset.UtcNow >= deadline)
                {
                    throw new TimeoutException($"The ledger server at {this.httpClient.BaseAddress} did not answer within {timeout.TotalSeconds:0} seconds.");
                }

                await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Lists the tenants the caller may open: the tenant picker.
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The tenants' IDs.</returns>
        public async Task<IReadOnlyList<Guid>> GetTenantsAsync(CancellationToken cancellationToken = default) =>
            await this.SendAsync<List<Guid>>(HttpMethod.Get, "v1/me/tenants", null, cancellationToken).ConfigureAwait(false) ?? new List<Guid>();

        /// <summary>
        /// Gets where a tenant's scheduled jobs stand.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The jobs the server has and the tenant's schedules' states.</returns>
        public async Task<TenantJobs> GetJobsAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            await this.SendAsync<TenantJobs>(HttpMethod.Get, $"v1/tenants/{tenantId}/jobs", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no jobs.");

        /// <summary>
        /// Gets one row of a table, by its key.
        /// </summary>
        /// <typeparam name="T">The table's DTO.</typeparam>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="table">The table.</param>
        /// <param name="key">The row's key, as it appears in its route.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The row.</returns>
        public async Task<T> GetAsync<T>(Guid tenantId, string table, string key, CancellationToken cancellationToken = default) =>
            await this.SendAsync<T>(HttpMethod.Get, $"{TablePath(tenantId, table)}/{Uri.EscapeDataString(key)}", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"The server returned no {table} {key}.");

        /// <summary>
        /// Asks for a task to run now, by inserting a JobRun row as Requested, and waits until it has ended or been refused.
        /// The run stays in the tenant's log, with its outcome.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="job">The task's key.</param>
        /// <param name="timeout">How long to wait for it to end.</param>
        /// <param name="cancellationToken">Cancels the wait (not the run).</param>
        /// <returns>The run as it ended (or as it stood at the timeout).</returns>
        public async Task<JobRunDto> RunJobAsync(Guid tenantId, string job, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            var id = Guid.CreateVersion7();
            await this.InsertAsync(tenantId, "JobRun", new JobRunDto { JobRunId = id, Job = job, Reason = JobRunReason.Hand, Status = JobRunStatus.Requested, RequestedTime = DateTimeOffset.UtcNow }, cancellationToken).ConfigureAwait(false);
            var deadline = DateTimeOffset.UtcNow + timeout;
            while (true)
            {
                var run = await this.GetAsync<JobRunDto>(tenantId, "JobRun", id.ToString(), cancellationToken).ConfigureAwait(false);
                if (run.Status is not (JobRunStatus.Requested or JobRunStatus.Running) || DateTimeOffset.UtcNow >= deadline)
                {
                    return run;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Gets the state of a tenant's orders, from the rules' latest snapshot.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The orders.  The server answers 409 while the rules engine hasn't run for the tenant.</returns>
        public async Task<TenantOrders> GetOrdersAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            await this.SendAsync<TenantOrders>(HttpMethod.Get, $"v1/tenants/{tenantId}/orders", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no orders.");

        /// <summary>
        /// Gets what a tenant's events add up to: its holdings and cash, from the rules' latest snapshot.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The holdings.  The server answers 409 while the rules haven't run for the tenant.</returns>
        public async Task<TenantHoldings> GetHoldingsAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            await this.SendAsync<TenantHoldings>(HttpMethod.Get, $"v1/tenants/{tenantId}/holdings", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no holdings.");

        /// <summary>
        /// Gets the caller's own user key in a tenant: what their own rows (their favorites) are keyed by.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The key.  The server answers 404 for a caller with no user row there (a tool, or not a member).</returns>
        public async Task<Guid> GetMyUserIdAsync(Guid tenantId, CancellationToken cancellationToken = default) =>
            (await this.SendAsync<MyUser>(HttpMethod.Get, $"v1/tenants/{tenantId}/me", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no user.")).UserId;

        /// <summary>
        /// Opens a Play Money brokerage account at the Play Money Brokerage, with nothing in it; opening it again changes
        /// nothing.  What goes in it is then entered as its cash (<see cref="EnterHoldingsAsync"/>).
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>Its number and name at the broker.  The server answers 422 for an account that isn't held there.</returns>
        public async Task<BrokerAccountOpened> OpenBrokerAccountAsync(Guid tenantId, Guid accountId, CancellationToken cancellationToken = default) =>
            await this.SendAsync<BrokerAccountOpened>(HttpMethod.Post, $"v1/tenants/{tenantId}/accounts/{accountId}/open", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no account.");

        /// <summary>
        /// Enters a new Play Money account's opening balance.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">The balance.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it.  The server answers 409 for an account that has entries, and 422 for one that isn't Play Money's.</returns>
        public async Task<TransactionResult> EnterOpeningBalanceAsync(Guid tenantId, Guid accountId, OpeningBalanceRequest request, CancellationToken cancellationToken = default) =>
            await this.SendAsync<TransactionResult>(HttpMethod.Post, $"v1/tenants/{tenantId}/accounts/{accountId}/opening-balance", request, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no result.");

        /// <summary>
        /// Enters what a Play Money account should hold.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">What it should hold.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it.  The server answers 422 for an account that isn't Play Money's.</returns>
        public async Task<TransactionResult> EnterHoldingsAsync(Guid tenantId, Guid accountId, HoldingsChangeRequest request, CancellationToken cancellationToken = default) =>
            await this.SendAsync<TransactionResult>(HttpMethod.Post, $"v1/tenants/{tenantId}/accounts/{accountId}/holdings", request, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no result.");

        /// <summary>
        /// Puts a made-up person on the leaderboard, with their name and picture.  Only an allowed tool may.
        /// </summary>
        /// <param name="tenantId">Their household.</param>
        /// <param name="subject">The subject of their identity (<see cref="SampleIdentity"/>).</param>
        /// <param name="request">What others see, and the portfolio.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The entry.  The server answers 404 for anyone who isn't one of the household's made-up people.</returns>
        public async Task<LeaderboardEntry> PublishSampleAsync(Guid tenantId, string subject, SampleEntryRequest request, CancellationToken cancellationToken = default) =>
            await this.SendAsync<LeaderboardEntry>(HttpMethod.Put, SamplePath(tenantId, subject), request, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no entry.");

        /// <summary>
        /// Takes a made-up person off the leaderboard; does nothing if they aren't on it.  Only an allowed tool may.
        /// </summary>
        /// <param name="tenantId">Their household.</param>
        /// <param name="subject">The subject of their identity.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>A task that ends once they are off it.</returns>
        public Task RemoveSampleAsync(Guid tenantId, string subject, CancellationToken cancellationToken = default) =>
            this.SendAsync<object>(HttpMethod.Delete, SamplePath(tenantId, subject), null, cancellationToken);

        /// <summary>
        /// Clears a trade that didn't fill; the rules then discard it, both legs.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="tradeAllocationId">The trade.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>A task that ends once the clear is durable.  The server answers 409 for a trade that hasn't failed.</returns>
        public Task ClearFailedTradeAsync(Guid tenantId, Guid tradeAllocationId, CancellationToken cancellationToken = default) =>
            this.SendAsync<object>(HttpMethod.Post, $"v1/tenants/{tenantId}/failed-trades/{tradeAllocationId}/clear", null, cancellationToken);

        /// <summary>
        /// Gets each account's performance: statistics measured from its daily returns, and its days if asked for.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="days">Whether to include each day.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The statistics.  The server answers 409 while the rules haven't run for the tenant.</returns>
        public async Task<TenantStatistics> GetStatisticsAsync(Guid tenantId, bool days = false, CancellationToken cancellationToken = default) =>
            await this.SendAsync<TenantStatistics>(HttpMethod.Get, $"v1/tenants/{tenantId}/statistics?days={(days ? "true" : "false")}", null, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The server returned no statistics.");

        /// <summary>
        /// Lists a table's rows in a tenant.
        /// </summary>
        /// <typeparam name="T">The table's DTO.</typeparam>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="table">The table.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The rows.</returns>
        public async Task<IReadOnlyList<T>> ListAsync<T>(Guid tenantId, string table, CancellationToken cancellationToken = default) =>
            await this.SendAsync<List<T>>(HttpMethod.Get, TablePath(tenantId, table), null, cancellationToken).ConfigureAwait(false) ?? new List<T>();

        /// <summary>
        /// Lists a table's rows in a tenant as raw JSON, for export.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="table">The table.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The rows.</returns>
        public Task<IReadOnlyList<JsonElement>> ListRowsAsync(Guid tenantId, string table, CancellationToken cancellationToken = default) =>
            this.ListAsync<JsonElement>(tenantId, table, cancellationToken);

        /// <summary>
        /// Inserts a row.
        /// </summary>
        /// <typeparam name="T">The table's DTO.</typeparam>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="table">The table.</param>
        /// <param name="row">The row, with its key: the client always supplies keys.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The row as stored, with its version.</returns>
        public async Task<T> InsertAsync<T>(Guid tenantId, string table, T row, CancellationToken cancellationToken = default) =>
            (await this.SendAsync<T>(HttpMethod.Post, TablePath(tenantId, table), row, cancellationToken).ConfigureAwait(false))!;

        /// <summary>
        /// Updates a row at the version it was read at.
        /// </summary>
        /// <typeparam name="T">The table's DTO.</typeparam>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="table">The table.</param>
        /// <param name="key">The row's key columns, in order.</param>
        /// <param name="row">The row's new values, with the version it was read at.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The row as stored, with its new version.</returns>
        public async Task<T> UpdateAsync<T>(Guid tenantId, string table, object[] key, T row, CancellationToken cancellationToken = default) =>
            (await this.SendAsync<T>(HttpMethod.Put, RowPath(tenantId, table, key), row, cancellationToken).ConfigureAwait(false))!;

        /// <summary>
        /// Deletes a row at the version it was read at.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="table">The table.</param>
        /// <param name="key">The row's key columns, in order.</param>
        /// <param name="rowVersion">The version it was read at.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>A task that completes when the row is deleted.</returns>
        public Task DeleteAsync(Guid tenantId, string table, object[] key, long rowVersion, CancellationToken cancellationToken = default) =>
            this.SendAsync<JsonElement?>(HttpMethod.Delete, $"{RowPath(tenantId, table, key)}?rowVersion={rowVersion.ToString(CultureInfo.InvariantCulture)}", null, cancellationToken);

        /// <summary>
        /// Applies a script as one batch: every operation commits, or none does.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="script">The script.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>Each operation's result, in order: the stored row for an insert or update, null for a delete.</returns>
        public async Task<IReadOnlyList<JsonElement>> ApplyAsync(Guid tenantId, LedgerScript script, CancellationToken cancellationToken = default) =>
            await this.SendAsync<List<JsonElement>>(HttpMethod.Post, $"v1/tenants/{tenantId}/batch", script, cancellationToken).ConfigureAwait(false) ?? new List<JsonElement>();

        /// <summary>
        /// Applies a script in order, in batches of at most <paramref name="maximumOperations"/> operations, since the server
        /// limits a batch's size (10,000 operations by default).  Each batch commits as a unit, but the script as a whole does
        /// not: if one batch fails, the batches before it stay applied.  Running a load script again is safe, since inserting
        /// a row identical to a stored one returns the stored row.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="script">The script.  Parents come before their children, as in an exported script.</param>
        /// <param name="maximumOperations">The most operations per batch: the server's limit or less.</param>
        /// <param name="cancellationToken">Cancels the requests.</param>
        /// <returns>Each operation's result, in order: the stored row for an insert or update, null for a delete.</returns>
        public async Task<IReadOnlyList<JsonElement>> ApplyInBatchesAsync(Guid tenantId, LedgerScript script, int maximumOperations = DefaultMaximumBatchOperations, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(script);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumOperations);
            if (script.Operations.Count <= maximumOperations)
            {
                return await this.ApplyAsync(tenantId, script, cancellationToken).ConfigureAwait(false);
            }

            var results = new List<JsonElement>(script.Operations.Count);
            for (var start = 0; start < script.Operations.Count; start += maximumOperations)
            {
                var part = new LedgerScript();
                part.Operations.AddRange(script.Operations.Skip(start).Take(maximumOperations));
                results.AddRange(await this.ApplyAsync(tenantId, part, cancellationToken).ConfigureAwait(false));
            }

            return results;
        }

        /// <summary>
        /// Lists the server's optional services and whether each is on.  Only an allowed tool may.
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The services.</returns>
        public async Task<IReadOnlyList<ServiceState>> GetServicesAsync(CancellationToken cancellationToken = default) =>
            await this.SendAsync<List<ServiceState>>(HttpMethod.Get, ServicesPath, null, cancellationToken).ConfigureAwait(false) ?? new List<ServiceState>();

        /// <summary>
        /// Turns one of the server's optional services on for a while, or off.  Only an allowed tool may.
        /// </summary>
        /// <param name="name">The service, for example <c>market-feed</c>.</param>
        /// <param name="isOn">True to turn it on; false to turn it off.</param>
        /// <param name="duration">How long to stay on; null for the server's default (four hours).</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The service, as it is now.</returns>
        public async Task<ServiceState> SetServiceAsync(string name, bool isOn, TimeSpan? duration = null, CancellationToken cancellationToken = default) =>
            (await this.SendAsync<ServiceState>(HttpMethod.Put, $"{ServicesPath}/{Uri.EscapeDataString(name)}", new { isOn, duration }, cancellationToken).ConfigureAwait(false))!;

        /// <summary>
        /// Sends one transaction to a tenant's event log: every event committed, or none.  Sending it again is a no-op.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="transaction">The transaction.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it, once durable: committed, already committed, or refused with every problem.</returns>
        public async Task<TransactionResult> SendTransactionAsync(Guid tenantId, TransactionMessage transaction, CancellationToken cancellationToken = default)
        {
            using var request = await this.CreateRequestAsync(HttpMethod.Post, EventsPath(tenantId), cancellationToken).ConfigureAwait(false);
            request.Content = new StringContent(JsonSerializer.Serialize(transaction, EventMessages.Options), Encoding.UTF8, "application/json");
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity && text.Length > 0)
            {
                return JsonSerializer.Deserialize<TransactionResult>(text, EventMessages.Options)!;
            }

            throw new LedgerApiException(response.StatusCode, Describe(HttpMethod.Post, EventsPath(tenantId), response, text), text.Length == 0 ? null : text);
        }

        /// <summary>
        /// Sends transactions to a tenant's event log as one stream (JSON Lines): each committed or refused by itself, in
        /// order.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="transactions">The transactions.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of each, in order, once durable.</returns>
        public async Task<IReadOnlyList<TransactionResult>> SendTransactionsAsync(Guid tenantId, IEnumerable<TransactionMessage> transactions, CancellationToken cancellationToken = default)
        {
            var body = new StringBuilder();
            foreach (var transaction in transactions)
            {
                body.Append(EventMessages.WriteLine(transaction)).Append('\n');
            }

            using var request = await this.CreateRequestAsync(HttpMethod.Post, EventsPath(tenantId), cancellationToken).ConfigureAwait(false);
            request.Content = new StringContent(body.ToString(), Encoding.UTF8, EventMessages.StreamMediaType);
            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new LedgerApiException(response.StatusCode, Describe(HttpMethod.Post, EventsPath(tenantId), response, text), text.Length == 0 ? null : text);
            }

            return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(line => JsonSerializer.Deserialize<TransactionResult>(line, EventMessages.Options)!)
                .ToArray();
        }

        /// <summary>
        /// Sends transactions in streams of at most a few hundred and checks that each was committed (now or before).
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="transactions">The transactions, in order.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of each.</returns>
        /// <exception cref="InvalidOperationException">A transaction was refused: its problems, and those of any other refused (the rest were committed).</exception>
        public async Task<IReadOnlyList<TransactionResult>> CommitTransactionsAsync(Guid tenantId, IEnumerable<TransactionMessage> transactions, CancellationToken cancellationToken = default)
        {
            const int StreamSize = 500;
            var results = new List<TransactionResult>();
            foreach (var chunk in transactions.Chunk(StreamSize))
            {
                results.AddRange(await this.SendTransactionsAsync(tenantId, chunk, cancellationToken).ConfigureAwait(false));
            }

            var refused = results.Where(result => result.Status == TransactionStatus.Refused).ToArray();
            if (refused.Length > 0)
            {
                throw new InvalidOperationException(
                    $"{refused.Length} transaction(s) refused:" + string.Concat(refused.Select(result => $"{Environment.NewLine}  {result.TransactionId}: {string.Join("; ", result.Problems)}")));
            }

            return results;
        }

        /// <summary>
        /// Reads a tenant's event log as transactions, in order: every durable transaction after a sequence and, when
        /// following, each new one as it becomes durable, until cancelled.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="after">The sequence already read (0: from the start).</param>
        /// <param name="follow">Whether to keep reading new transactions.</param>
        /// <param name="cancellationToken">Ends the read.</param>
        /// <returns>The transactions.</returns>
        public async IAsyncEnumerable<TransactionMessage> ReadTransactionsAsync(Guid tenantId, long after = 0, bool follow = false, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var path = $"{EventsPath(tenantId)}?after={after}&follow={(follow ? "true" : "false")}";
            using var request = await this.CreateRequestAsync(HttpMethod.Get, path, cancellationToken).ConfigureAwait(false);
            using var response = await this.httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                throw new LedgerApiException(response.StatusCode, Describe(HttpMethod.Get, path, response, text), text.Length == 0 ? null : text);
            }

            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), Encoding.UTF8);
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                if (line.Length > 0)
                {
                    yield return EventMessages.ReadLine(line);
                }
            }
        }

        /// <summary>
        /// Signs a request in as this client's caller: the development caller's header, or a bearer token.  The generated sync
        /// client calls it for each of its requests.
        /// </summary>
        /// <param name="request">The request.</param>
        /// <param name="cancellationToken">Cancels getting a token.</param>
        /// <returns>A task that completes when the request is signed in.</returns>
        public async ValueTask AuthorizeAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (this.caller != null)
            {
                request.Headers.Add(DevelopmentCallers.Header, this.caller);
            }

            if (this.accessToken != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.accessToken(cancellationToken).ConfigureAwait(false));
            }
        }

        /// <summary>
        /// Creates the generated sync client for a tenant, signed in as this client's caller: it keeps the tables a view needs in
        /// a Replica, current with the server.
        /// </summary>
        /// <param name="ledger">The Replica.</param>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="tables">The tables (their parents are added); null for every table the caller may read.</param>
        /// <returns>The sync client.</returns>
        public AtlasLedger.Model.Replica.LedgerSyncClient Sync(Ledger ledger, Guid tenantId, IEnumerable<string>? tables = null) =>
            new AtlasLedger.Model.Replica.LedgerSyncClient(this.httpClient, ledger, tenantId, tables, this.AuthorizeAsync, SerializerOptions);

        private static string SamplePath(Guid tenantId, string subject) => $"v1/tenants/{tenantId}/sample-entries/{Uri.EscapeDataString(subject)}";

        private static string EventsPath(Guid tenantId) => $"v1/tenants/{tenantId}/events";

        private static string TablePath(Guid tenantId, string table) => $"v1/tenants/{tenantId}/{RouteSegment(table)}";

        /// <summary>
        /// Converts a table name to its route segment, as the generated controllers do: <c>OrderIntent</c> to <c>order-intent</c>.
        /// </summary>
        private static string RouteSegment(string table)
        {
            var builder = new StringBuilder(table.Length + 4);
            for (var index = 0; index < table.Length; index++)
            {
                if (index > 0 && char.IsUpper(table[index]))
                {
                    builder.Append('-');
                }

                builder.Append(char.ToLowerInvariant(table[index]));
            }

            return builder.ToString();
        }

        private static string RowPath(Guid tenantId, string table, object[] key) =>
            $"{TablePath(tenantId, table)}/{string.Join("/", key.Select(column => Uri.EscapeDataString(Convert.ToString(column, CultureInfo.InvariantCulture) ?? string.Empty)))}";

        private static string Describe(HttpMethod method, string path, HttpResponseMessage response, string text)
        {
            if (response.StatusCode == HttpStatusCode.UpgradeRequired)
            {
                var version = response.Headers.TryGetValues(Ledger.VersionHeader, out var versions) ? versions.FirstOrDefault() : "unknown";
                var fingerprint = response.Headers.TryGetValues(Ledger.FingerprintHeader, out var fingerprints) ? fingerprints.FirstOrDefault() : "unknown";
                return $"The server runs model {version} ({fingerprint}), but this client was built from model {Ledger.Version} ({Ledger.Fingerprint}). Rebuild the client from the server's model.";
            }

            var reason = text.Length == 0 ? string.Empty : $": {text}";
            return $"{method} {path} answered {(int)response.StatusCode} {response.StatusCode}{reason}";
        }

        private async Task<HttpRequestMessage> CreateRequestAsync(HttpMethod method, string path, CancellationToken cancellationToken)
        {
            var request = new HttpRequestMessage(method, path);
            Ledger.AddContractHeaders(request.Headers);
            if (this.caller != null)
            {
                request.Headers.Add(DevelopmentCallers.Header, this.caller);
            }

            if (this.accessToken != null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await this.accessToken(cancellationToken).ConfigureAwait(false));
            }

            return request;
        }

        private async Task<T?> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
        {
            using var request = await this.CreateRequestAsync(method, path, cancellationToken).ConfigureAwait(false);
            if (body != null)
            {
                request.Content = JsonContent.Create(body, body.GetType(), options: SerializerOptions);
            }

            using var response = await this.httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new LedgerApiException(response.StatusCode, Describe(method, path, response, text), text.Length == 0 ? null : text);
            }

            return text.Length == 0 ? default : JsonSerializer.Deserialize<T>(text, SerializerOptions);
        }
    }
}
