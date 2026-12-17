// <copyright file="ForwardTestRecorder.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.ForwardTest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Writes the forward test's accounts where its GitHub job can read them (founder, December 17, 2026): the ledger admits
    /// only the operator and the website, so the job can't ask it.  Each time the rules have published a newer snapshot of a
    /// forward-test tenant, its accounts (holdings, prices, orders with their fills, models, weights, targets, and each
    /// account's value at every close) are written as &lt;tenant&gt;/&lt;day&gt;.json and &lt;tenant&gt;/latest.json.  The day
    /// is the New York date, or the day before until 9:30 am, so the night's later snapshots (fills at the official close
    /// can come hours after four) replace the evening's.  The forward test reads each day's file and checks it against its
    /// rules; it never writes back.
    /// </summary>
    public sealed partial class ForwardTestRecorder : BackgroundService
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            Converters = { new JsonStringEnumConverter() },
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        };

        private static readonly TimeOnly Open = new(9, 30);

        private readonly HoldingsStore store;

        private readonly IForwardTestSink sink;

        private readonly ForwardTestOptions options;

        private readonly TimeProvider time;

        private readonly ILogger<ForwardTestRecorder> logger;

        private readonly Dictionary<Guid, DateTimeOffset> written = [];

        /// <summary>Initializes a new instance of the <see cref="ForwardTestRecorder"/> class.</summary>
        /// <param name="store">The rules' published snapshots.</param>
        /// <param name="sink">Where the record goes.</param>
        /// <param name="options">Which tenants, and how often.</param>
        /// <param name="time">The clock.</param>
        /// <param name="logger">The log.</param>
        public ForwardTestRecorder(HoldingsStore store, IForwardTestSink sink, IOptions<ForwardTestOptions> options, TimeProvider time, ILogger<ForwardTestRecorder> logger)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.store = store;
            this.sink = sink;
            this.options = options.Value;
            this.time = time;
            this.logger = logger;
        }

        /// <summary>The day a snapshot's file is named for: the New York date, or the day before until the open.</summary>
        /// <param name="asOf">When the snapshot was taken.</param>
        /// <returns>The day.</returns>
        public static DateOnly DayOf(DateTimeOffset asOf)
        {
            var local = TimeZoneInfo.ConvertTime(asOf, MarketCalendar.Zone).DateTime;
            var day = DateOnly.FromDateTime(local);
            return TimeOnly.FromDateTime(local) < Open ? day.AddDays(-1) : day;
        }

        /// <summary>Writes each forward-test tenant whose snapshot is newer than the last one written.</summary>
        /// <param name="cancellationToken">Stops the writing.</param>
        /// <returns>How many tenants were written.</returns>
        public async Task<int> WriteAsync(CancellationToken cancellationToken)
        {
            var count = 0;
            foreach (var tenantId in this.options.TenantIds)
            {
                if (this.store.Find(tenantId) is not { } snapshot
                    || (this.written.TryGetValue(tenantId, out var last) && last >= snapshot.AsOf))
                {
                    continue;
                }

                var day = DayOf(snapshot.AsOf);
                var json = JsonSerializer.Serialize(
                    new
                    {
                        snapshot.TenantId,
                        snapshot.AsOf,
                        Day = day,
                        snapshot.Accounts,
                        snapshot.Governances,
                        snapshot.Models,
                        snapshot.Weights,
                        snapshot.Targets,
                        snapshot.Positions,
                        snapshot.Prices,
                        snapshot.Orders,
                        snapshot.Flows,
                        snapshot.Histories,
                        snapshot.Breaches,
                    },
                    Json);
                await this.sink.WriteAsync($"{tenantId}/{day:yyyy-MM-dd}.json", json, cancellationToken).ConfigureAwait(false);
                await this.sink.WriteAsync($"{tenantId}/latest.json", json, cancellationToken).ConfigureAwait(false);
                this.written[tenantId] = snapshot.AsOf;
                this.LogWritten(tenantId, day, snapshot.AsOf);
                count++;
            }

            return count;
        }

        /// <inheritdoc/>
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await this.WriteAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
#pragma warning disable CA1031 // A failed write is logged and tried again next time; nothing else depends on it.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    this.LogFailed(exception);
                }

                await Task.Delay(this.options.Interval, this.time, stoppingToken).ConfigureAwait(false);
            }
        }

        [LoggerMessage(Level = LogLevel.Information, Message = "Forward test: tenant {TenantId} written for {Day} (snapshot of {AsOf}).")]
        private partial void LogWritten(Guid tenantId, DateOnly day, DateTimeOffset asOf);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Forward test: the record couldn't be written; it is tried again at the next interval.")]
        private partial void LogFailed(Exception exception);
    }
}
