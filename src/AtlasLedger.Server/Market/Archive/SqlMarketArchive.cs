// <copyright file="SqlMarketArchive.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Ranking;
    using Microsoft.Data.SqlClient;

    /// <summary>
    /// The market archive in the ledger's SQL database, in the <c>eodhd</c> schema (created by the schema's EodhdDbContext
    /// migrations).  An add bulk-copies the rows into a temporary table and, in one transaction, inserts each row whose key
    /// has nothing kept, or whose last kept row differs or was removed; with a whole fetch, it also inserts a removed row for
    /// anything kept within it that the fetch didn't return.  Never an update or a delete.  A read takes the last row for
    /// each key at or before its time and leaves out the removed.  Steps wait out a database that isn't answering, as the
    /// ranking store's do.
    /// </summary>
    public sealed class SqlMarketArchive : IMarketArchive
    {
        private static readonly Shape<ArchivedBar> Bars = new(
            "eodhd.DailyBar",
            [("Code", "nvarchar(32)"), ("Exchange", "nvarchar(16)"), ("Date", "date")],
            "Date",
            [("Open", "decimal(19,6)"), ("High", "decimal(19,6)"), ("Low", "decimal(19,6)"), ("Close", "decimal(19,6)"), ("AdjustedClose", "decimal(19,6)"), ("Volume", "bigint")],
            bar => [bar.Code, bar.Exchange, Date(bar.Date), bar.Open, bar.High, bar.Low, bar.Close, bar.AdjustedClose, bar.Volume],
            reader => new ArchivedBar(reader.GetString(0), reader.GetString(1), Day(reader, 2), reader.GetDecimal(3), reader.GetDecimal(4), reader.GetDecimal(5), reader.GetDecimal(6), reader.GetDecimal(7), reader.GetInt64(8)));

        private static readonly Shape<ArchivedDividend> Dividends = new(
            "eodhd.Dividend",
            [("Code", "nvarchar(32)"), ("Exchange", "nvarchar(16)"), ("ExDate", "date")],
            "ExDate",
            [("Value", "decimal(19,6)"), ("UnadjustedValue", "decimal(19,6)"), ("Currency", "nvarchar(8)"), ("DeclarationDate", "date"), ("RecordDate", "date"), ("PaymentDate", "date"), ("Period", "nvarchar(32)")],
            dividend => [dividend.Code, dividend.Exchange, Date(dividend.ExDate), dividend.Value, dividend.UnadjustedValue, dividend.Currency, Date(dividend.DeclarationDate), Date(dividend.RecordDate), Date(dividend.PaymentDate), (object?)dividend.Period ?? DBNull.Value],
            reader => new ArchivedDividend(reader.GetString(0), reader.GetString(1), Day(reader, 2), reader.GetDecimal(3), reader.GetDecimal(4), reader.GetString(5), MaybeDay(reader, 6), MaybeDay(reader, 7), MaybeDay(reader, 8), reader.IsDBNull(9) ? null : reader.GetString(9)));

        private static readonly Shape<ArchivedSplit> Splits = new(
            "eodhd.Split",
            [("Code", "nvarchar(32)"), ("Exchange", "nvarchar(16)"), ("Date", "date")],
            "Date",
            [("Ratio", "nvarchar(48)")],
            split => [split.Code, split.Exchange, Date(split.Date), split.Ratio],
            reader => new ArchivedSplit(reader.GetString(0), reader.GetString(1), Day(reader, 2), reader.GetString(3)));

        private static readonly Shape<ArchivedListing> Listings = new(
            "eodhd.Listing",
            [("Code", "nvarchar(32)"), ("Exchange", "nvarchar(16)")],
            null,
            [("Name", "nvarchar(256)"), ("Venue", "nvarchar(32)"), ("Country", "nvarchar(64)"), ("Currency", "nvarchar(8)"), ("Type", "nvarchar(48)"), ("Isin", "nvarchar(16)"), ("IsDelisted", "bit")],
            listing => [listing.Code, listing.Exchange, listing.Name, listing.Venue, listing.Country, listing.Currency, listing.Type, (object?)listing.Isin ?? DBNull.Value, listing.IsDelisted],
            reader => new ArchivedListing(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7), reader.GetBoolean(8)));

        private static readonly Shape<ArchivedShareCount> ShareCounts = new(
            "eodhd.ShareCount",
            [("Code", "nvarchar(32)"), ("Exchange", "nvarchar(16)"), ("PeriodEnd", "date"), ("Period", "int")],
            "PeriodEnd",
            [("Shares", "decimal(24,4)")],
            count => [count.Code, count.Exchange, Date(count.PeriodEnd), (int)count.Period, count.Shares],
            reader => new ArchivedShareCount(reader.GetString(0), reader.GetString(1), Day(reader, 2), (ArchivePeriod)reader.GetInt32(3), reader.GetDecimal(4)));

        private static readonly Shape<ArchivedRate> Rates = new(
            "eodhd.Rate",
            [("Code", "nvarchar(32)"), ("Date", "date")],
            "Date",
            [("Rate", "decimal(9,6)")],
            rate => [rate.Code, Date(rate.Date), rate.Rate],
            reader => new ArchivedRate(reader.GetString(0), Day(reader, 1), reader.GetDecimal(2)));

        private readonly string connectionString;

        /// <summary>
        /// Initializes a new instance of the <see cref="SqlMarketArchive"/> class.
        /// </summary>
        /// <param name="connectionString">The ledger database's connection string.</param>
        public SqlMarketArchive(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            this.connectionString = connectionString;
        }

        /// <summary>Gets or sets how long to wait between tries of a step that failed with a transient error.</summary>
        public TimeSpan RetryDelay { get; set; } = SqlRankingStore.RetryDelay;

        /// <inheritdoc/>
        public Task<int> AddBarsAsync(IReadOnlyList<ArchivedBar> bars, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken) =>
            this.AddAsync(Bars, bars, fetchedAt, whole, cancellationToken);

        /// <inheritdoc/>
        public Task<int> AddDividendsAsync(IReadOnlyList<ArchivedDividend> dividends, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken) =>
            this.AddAsync(Dividends, dividends, fetchedAt, whole, cancellationToken);

        /// <inheritdoc/>
        public Task<int> AddSplitsAsync(IReadOnlyList<ArchivedSplit> splits, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken) =>
            this.AddAsync(Splits, splits, fetchedAt, whole, cancellationToken);

        /// <inheritdoc/>
        public Task<int> AddListingsAsync(IReadOnlyList<ArchivedListing> listings, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken) =>
            this.AddAsync(Listings, listings, fetchedAt, whole, cancellationToken);

        /// <inheritdoc/>
        public Task<int> AddShareCountsAsync(IReadOnlyList<ArchivedShareCount> counts, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken) =>
            this.AddAsync(ShareCounts, counts, fetchedAt, whole, cancellationToken);

        /// <inheritdoc/>
        public Task<int> AddRatesAsync(IReadOnlyList<ArchivedRate> rates, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken) =>
            this.AddAsync(Rates, rates, fetchedAt, whole, cancellationToken);

        /// <inheritdoc/>
        public Task<bool> AddFundamentalsAsync(ArchivedFundamentals fundamentals, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(fundamentals);
            var hash = SHA256.HashData(fundamentals.Body);
            return SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        """
                        INSERT INTO eodhd.Fundamentals (Code, Exchange, FetchedAt, Sections, BodyHash, Body)
                        SELECT @code, @exchange, @fetchedAt, @sections, @hash, @body
                        WHERE NOT EXISTS (
                            SELECT 1 FROM (
                                SELECT TOP (1) BodyHash FROM eodhd.Fundamentals
                                WHERE Code = @code AND Exchange = @exchange AND Sections = @sections ORDER BY FetchedAt DESC) last
                            WHERE last.BodyHash = @hash);
                        """,
                        connection);
                    Listing(command.Parameters, fundamentals.Code, fundamentals.Exchange);
                    command.Parameters.Add("@fetchedAt", SqlDbType.DateTime2, 3).Value = Utc(fundamentals.FetchedAt);
                    command.Parameters.Add("@sections", SqlDbType.NVarChar, 128).Value = fundamentals.Sections;
                    command.Parameters.Add("@hash", SqlDbType.Binary, 32).Value = hash;
                    command.Parameters.Add("@body", SqlDbType.VarBinary, -1).Value = SqlVendorAnswerStore.Compress(fundamentals.Body);
                    return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) > 0;
                },
                this.RetryDelay,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedBar>> ReadBarsAsync(string code, string exchange, DateOnly from, DateOnly through, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(Bars, "t.Code = @code AND t.Exchange = @exchange AND t.[Date] >= @from AND t.[Date] <= @through", "[Date]", parameters => Range(Listing(parameters, code, exchange), from, through), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedBar>> ReadDayAsync(string exchange, DateOnly day, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(Bars, "t.Exchange = @exchange AND t.[Date] = @from", "Code", parameters => Range(Exchange(parameters, exchange), day, null), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedDividend>> ReadDividendsAsync(string code, string exchange, DateOnly from, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(Dividends, "t.Code = @code AND t.Exchange = @exchange AND t.ExDate >= @from", "ExDate", parameters => Range(Listing(parameters, code, exchange), from, null), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedSplit>> ReadSplitsAsync(string code, string exchange, DateOnly from, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(Splits, "t.Code = @code AND t.Exchange = @exchange AND t.[Date] >= @from", "[Date]", parameters => Range(Listing(parameters, code, exchange), from, null), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedListing>> ReadListingsAsync(string exchange, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(Listings, "t.Exchange = @exchange", "Code", parameters => Exchange(parameters, exchange), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedShareCount>> ReadShareCountsAsync(string code, string exchange, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(ShareCounts, "t.Code = @code AND t.Exchange = @exchange", "PeriodEnd, Period", parameters => Listing(parameters, code, exchange), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<ArchivedRate>> ReadRatesAsync(string code, DateOnly from, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            this.ReadAsync(Rates, "t.Code = @code AND t.[Date] >= @from", "[Date]", parameters => Range(Code(parameters, code), from, null), asOf, cancellationToken);

        /// <inheritdoc/>
        public Task<ArchivedFundamentals?> ReadFundamentalsAsync(string code, string exchange, string sections, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        "SELECT TOP (1) FetchedAt, Body FROM eodhd.Fundamentals WHERE Code = @code AND Exchange = @exchange AND Sections = @sections AND FetchedAt <= @asOf ORDER BY FetchedAt DESC;",
                        connection);
                    Listing(command.Parameters, code, exchange);
                    command.Parameters.Add("@sections", SqlDbType.NVarChar, 128).Value = sections;
                    command.Parameters.Add("@asOf", SqlDbType.DateTime2, 3).Value = AsOf(asOf);
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                        ? new ArchivedFundamentals(code, exchange, sections, Instant(reader, 0), SqlVendorAnswerStore.Decompress((byte[])reader[1]))
                        : null;
                },
                this.RetryDelay,
                cancellationToken);

        /// <inheritdoc/>
        public Task<ArchiveCoverage?> GetCoverageAsync(ArchiveSeries series, string code, string exchange, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand("SELECT [From], Through, CheckedAt, WholeAt FROM eodhd.Coverage WHERE Series = @series AND Code = @code AND Exchange = @exchange;", connection);
                    command.Parameters.Add("@series", SqlDbType.Int).Value = (int)series;
                    Listing(command.Parameters, code, exchange);
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                        ? new ArchiveCoverage(series, code, exchange, Day(reader, 0), Day(reader, 1), Instant(reader, 2), Instant(reader, 3))
                        : null;
                },
                this.RetryDelay,
                cancellationToken);

        /// <inheritdoc/>
        public Task SetCoverageAsync(ArchiveCoverage coverage, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(coverage);
            return SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        """
                        UPDATE eodhd.Coverage SET [From] = @from, Through = @through, CheckedAt = @checkedAt, WholeAt = @wholeAt WHERE Series = @series AND Code = @code AND Exchange = @exchange;
                        IF @@ROWCOUNT = 0 INSERT INTO eodhd.Coverage (Series, Code, Exchange, [From], Through, CheckedAt, WholeAt) VALUES (@series, @code, @exchange, @from, @through, @checkedAt, @wholeAt);
                        """,
                        connection);
                    command.Parameters.Add("@series", SqlDbType.Int).Value = (int)coverage.Series;
                    Range(Listing(command.Parameters, coverage.Code, coverage.Exchange), coverage.From, coverage.Through);
                    command.Parameters.Add("@checkedAt", SqlDbType.DateTime2, 3).Value = Utc(coverage.CheckedAt);
                    command.Parameters.Add("@wholeAt", SqlDbType.DateTime2, 3).Value = Utc(coverage.WholeAt);
                    return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                },
                this.RetryDelay,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task AddFetchAsync(ArchiveFetch fetch, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(fetch);
            return SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        "INSERT INTO eodhd.[Fetch] (Endpoint, Request, FetchedAt, [Day], Calls, [Rows], Added, Outcome, Message) VALUES (@endpoint, @request, @fetchedAt, @day, @calls, @rows, @added, @outcome, @message);",
                        connection);
                    command.Parameters.Add("@endpoint", SqlDbType.NVarChar, 48).Value = fetch.Endpoint;
                    command.Parameters.Add("@request", SqlDbType.NVarChar, 400).Value = fetch.Request;
                    command.Parameters.Add("@fetchedAt", SqlDbType.DateTime2, 3).Value = Utc(fetch.FetchedAt);
                    command.Parameters.Add("@day", SqlDbType.Date).Value = Date(fetch.Day);
                    command.Parameters.Add("@calls", SqlDbType.Int).Value = fetch.Calls;
                    command.Parameters.Add("@rows", SqlDbType.Int).Value = fetch.Rows;
                    command.Parameters.Add("@added", SqlDbType.Int).Value = fetch.Added;
                    command.Parameters.Add("@outcome", SqlDbType.Int).Value = (int)fetch.Outcome;
                    command.Parameters.Add("@message", SqlDbType.NVarChar, 400).Value = fetch.Message is { } message ? message[..Math.Min(400, message.Length)] : DBNull.Value;
                    return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                },
                this.RetryDelay,
                cancellationToken);
        }

        /// <inheritdoc/>
        public Task<IReadOnlySet<DateOnly>> ReadAnsweredDaysAsync(string endpoint, DateOnly from, DateOnly through, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        "SELECT DISTINCT [Day] FROM eodhd.[Fetch] WHERE Endpoint = @endpoint AND Outcome = @answered AND [Day] >= @from AND [Day] <= @through;",
                        connection);
                    command.Parameters.Add("@endpoint", SqlDbType.NVarChar, 48).Value = endpoint;
                    command.Parameters.Add("@answered", SqlDbType.Int).Value = (int)ArchiveFetchOutcome.Answered;
                    Range(command.Parameters, from, through);
                    var days = new HashSet<DateOnly>();
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        days.Add(Day(reader, 0));
                    }

                    return (IReadOnlySet<DateOnly>)days;
                },
                this.RetryDelay,
                cancellationToken);

        /// <inheritdoc/>
        public Task<DateTimeOffset?> ReadAnsweredAtAsync(string endpoint, DateOnly day, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        "SELECT MAX(FetchedAt) FROM eodhd.[Fetch] WHERE Endpoint = @endpoint AND Outcome = @answered AND [Day] = @from;",
                        connection);
                    command.Parameters.Add("@endpoint", SqlDbType.NVarChar, 48).Value = endpoint;
                    command.Parameters.Add("@answered", SqlDbType.Int).Value = (int)ArchiveFetchOutcome.Answered;
                    Range(command.Parameters, day, null);
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) && !reader.IsDBNull(0) ? Instant(reader, 0) : (DateTimeOffset?)null;
                },
                this.RetryDelay,
                cancellationToken);

        private static object Date(DateOnly? day) => day is { } value ? value.ToDateTime(TimeOnly.MinValue) : DBNull.Value;

        private static DateOnly Day(SqlDataReader reader, int ordinal) => DateOnly.FromDateTime(reader.GetDateTime(ordinal));

        private static DateOnly? MaybeDay(SqlDataReader reader, int ordinal) => reader.IsDBNull(ordinal) ? null : Day(reader, ordinal);

        private static DateTimeOffset Instant(SqlDataReader reader, int ordinal) => new(DateTime.SpecifyKind(reader.GetDateTime(ordinal), DateTimeKind.Utc));

        /// <summary>A time as the archive keeps it: UTC, to the millisecond (datetime2(3)), so what is written is what is read.</summary>
        private static DateTime Utc(DateTimeOffset time)
        {
            var utc = time.UtcDateTime;
            return new DateTime(utc.Ticks - (utc.Ticks % TimeSpan.TicksPerMillisecond), DateTimeKind.Utc);
        }

        private static DateTime AsOf(DateTimeOffset? asOf) => asOf is { } time ? Utc(time) : new DateTime(9999, 12, 31, 0, 0, 0, DateTimeKind.Utc);

        private static SqlParameterCollection Listing(SqlParameterCollection parameters, string code, string exchange)
        {
            Code(parameters, code);
            return Exchange(parameters, exchange);
        }

        private static SqlParameterCollection Code(SqlParameterCollection parameters, string code)
        {
            ArgumentNullException.ThrowIfNull(code);
            parameters.Add("@code", SqlDbType.NVarChar, 32).Value = code;
            return parameters;
        }

        private static SqlParameterCollection Exchange(SqlParameterCollection parameters, string exchange)
        {
            ArgumentNullException.ThrowIfNull(exchange);
            parameters.Add("@exchange", SqlDbType.NVarChar, 16).Value = exchange;
            return parameters;
        }

        private static SqlParameterCollection Range(SqlParameterCollection parameters, DateOnly from, DateOnly? through)
        {
            parameters.Add("@from", SqlDbType.Date).Value = Date(from);
            if (through is { } last)
            {
                parameters.Add("@through", SqlDbType.Date).Value = Date(last);
            }

            return parameters;
        }

        /// <summary>The scope's condition on the kept rows (alias t), with its parameters.</summary>
        private static string ScopeCondition<T>(Shape<T> shape, ArchiveScope scope, SqlParameterCollection parameters)
        {
            var conditions = new List<string>();
            if (shape.Keys.Any(key => key.Name == "Exchange"))
            {
                conditions.Add("t.Exchange = @scopeExchange");
                parameters.Add("@scopeExchange", SqlDbType.NVarChar, 16).Value = scope.Exchange;
            }

            if (scope.Code is { } code)
            {
                conditions.Add("t.Code = @scopeCode");
                parameters.Add("@scopeCode", SqlDbType.NVarChar, 32).Value = code;
            }

            if (shape.DateKey is { } dateKey && scope.From is { } from)
            {
                conditions.Add($"t.[{dateKey}] >= @scopeFrom");
                parameters.Add("@scopeFrom", SqlDbType.Date).Value = Date(from);
            }

            if (shape.DateKey is { } lastKey && scope.Through is { } through)
            {
                conditions.Add($"t.[{lastKey}] <= @scopeThrough");
                parameters.Add("@scopeThrough", SqlDbType.Date).Value = Date(through);
            }

            return conditions.Count == 0 ? "1 = 1" : string.Join(" AND ", conditions);
        }

        private async Task<SqlConnection> OpenAsync(CancellationToken cancellationToken)
        {
            var connection = new SqlConnection(this.connectionString);
            try
            {
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                return connection;
            }
            catch
            {
                await connection.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }

        private Task<int> AddAsync<T>(Shape<T> shape, IReadOnlyList<T> rows, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(rows);
            if (rows.Count == 0 && whole is null)
            {
                return Task.FromResult(0);
            }

            return SqlRankingStore.WithRetriesAsync(() => this.AddOnceAsync(shape, rows, fetchedAt, whole, cancellationToken), this.RetryDelay, cancellationToken);
        }

        private async Task<int> AddOnceAsync<T>(Shape<T> shape, IReadOnlyList<T> rows, DateTimeOffset fetchedAt, ArchiveScope? whole, CancellationToken cancellationToken)
        {
            await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            // The fetched rows, into a temporary table keyed like the archive's (less FetchedAt).  The vendor sometimes sends a
            // key twice; the last one counts.
            var keys = shape.Keys.Select(key => key.Name).ToArray();
            var values = shape.Values.Select(value => value.Name).ToArray();
            var all = keys.Concat(values).ToArray();
            var columns = string.Join(", ", shape.Keys.Select(key => $"[{key.Name}] {key.Type} NOT NULL").Concat(shape.Values.Select(value => $"[{value.Name}] {value.Type} NULL")));
            await using (var create = new SqlCommand($"CREATE TABLE #Rows ({columns}, PRIMARY KEY ({string.Join(", ", keys.Select(key => $"[{key}]"))}));", connection, transaction))
            {
                await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var table = new DataTable();
            foreach (var name in all)
            {
                table.Columns.Add(name, typeof(object));
            }

            var seen = new Dictionary<string, DataRow>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var cells = shape.ToRow(row);
                var key = string.Join("\u001f", cells.Take(keys.Length).Select(cell => Convert.ToString(cell, System.Globalization.CultureInfo.InvariantCulture)?.ToUpperInvariant()));
                if (seen.TryGetValue(key, out var earlier))
                {
                    table.Rows.Remove(earlier);
                }

                seen[key] = table.Rows.Add(cells);
            }

            if (table.Rows.Count > 0)
            {
                using var copy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "#Rows", BulkCopyTimeout = 600 };
                foreach (var name in all)
                {
                    copy.ColumnMappings.Add(name, name);
                }

                await copy.WriteToServerAsync(table, cancellationToken).ConfigureAwait(false);
            }

            // New, changed, or back after a removal: a new row.  The last kept row for each fetched key is found by the key.
            var sameKey = string.Join(" AND ", keys.Select(key => $"l.[{key}] = r.[{key}]"));
            var differs = string.Join(" OR ", values.Select(value => $"NOT (l.[{value}] = r.[{value}] OR (l.[{value}] IS NULL AND r.[{value}] IS NULL))"));
            var keyList = string.Join(", ", keys.Select(key => $"[{key}]"));
            var valueList = string.Join(", ", values.Select(value => $"[{value}]"));
            var sql = $"""
                INSERT INTO {shape.Table} ({keyList}, FetchedAt, {valueList}, IsRemoved)
                SELECT {string.Join(", ", keys.Select(key => $"r.[{key}]"))}, @fetchedAt, {string.Join(", ", values.Select(value => $"r.[{value}]"))}, 0
                FROM #Rows r
                OUTER APPLY (
                    SELECT TOP (1) k.* FROM {shape.Table} k
                    WHERE {string.Join(" AND ", keys.Select(key => $"k.[{key}] = r.[{key}]"))}
                    ORDER BY k.FetchedAt DESC) l
                WHERE l.FetchedAt IS NULL OR l.IsRemoved = 1 OR {differs};
                SELECT @@ROWCOUNT;
                """;
            int added;
            await using (var insert = new SqlCommand(sql, connection, transaction) { CommandTimeout = 600 })
            {
                insert.Parameters.Add("@fetchedAt", SqlDbType.DateTime2, 3).Value = Utc(fetchedAt);
                added = (int)(await insert.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0);
            }

            // A whole fetch: what is kept within it, not removed, and not fetched, the vendor no longer has.
            if (whole is { } scope)
            {
                await using var remove = new SqlCommand { Connection = connection, Transaction = transaction, CommandTimeout = 600 };
                var condition = ScopeCondition(shape, scope, remove.Parameters);
                var partition = string.Join(", ", keys.Select(key => $"t.[{key}]"));
                remove.CommandText = $"""
                    INSERT INTO {shape.Table} ({keyList}, FetchedAt, {valueList}, IsRemoved)
                    SELECT {string.Join(", ", keys.Select(key => $"l.[{key}]"))}, @fetchedAt, {string.Join(", ", values.Select(value => $"l.[{value}]"))}, 1
                    FROM (
                        SELECT t.*, ROW_NUMBER() OVER (PARTITION BY {partition} ORDER BY t.FetchedAt DESC) AS Latest
                        FROM {shape.Table} t
                        WHERE {condition} AND t.FetchedAt < @fetchedAt) l
                    WHERE l.Latest = 1 AND l.IsRemoved = 0
                        AND NOT EXISTS (SELECT 1 FROM #Rows r WHERE {sameKey});
                    SELECT @@ROWCOUNT;
                    """;
                remove.Parameters.Add("@fetchedAt", SqlDbType.DateTime2, 3).Value = Utc(fetchedAt);
                added += (int)(await remove.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) ?? 0);
            }

            await using (var drop = new SqlCommand("DROP TABLE #Rows;", connection, transaction))
            {
                await drop.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return added;
        }

        private Task<IReadOnlyList<T>> ReadAsync<T>(Shape<T> shape, string condition, string order, Action<SqlParameterCollection> parameters, DateTimeOffset? asOf, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    var keys = shape.Keys.Select(key => key.Name).ToArray();
                    var all = keys.Concat(shape.Values.Select(value => value.Name)).Select(name => $"x.[{name}]");
                    var partition = string.Join(", ", keys.Select(key => $"t.[{key}]"));
                    await using var connection = await this.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(
                        $"""
                        SELECT {string.Join(", ", all)}
                        FROM (
                            SELECT t.*, ROW_NUMBER() OVER (PARTITION BY {partition} ORDER BY t.FetchedAt DESC) AS Latest
                            FROM {shape.Table} t
                            WHERE {condition} AND t.FetchedAt <= @asOf) x
                        WHERE x.Latest = 1 AND x.IsRemoved = 0
                        ORDER BY {order};
                        """,
                        connection)
                    {
                        CommandTimeout = 600,
                    };
                    parameters(command.Parameters);
                    command.Parameters.Add("@asOf", SqlDbType.DateTime2, 3).Value = AsOf(asOf);
                    var items = new List<T>();
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        items.Add(shape.FromRow(reader));
                    }

                    return (IReadOnlyList<T>)items;
                },
                this.RetryDelay,
                cancellationToken);

        /// <summary>A table's shape: its keys (less FetchedAt), the key that is a day, its values, and how a row maps to them.</summary>
        private sealed record Shape<T>(
            string Table,
            IReadOnlyList<(string Name, string Type)> Keys,
            string? DateKey,
            IReadOnlyList<(string Name, string Type)> Values,
            Func<T, object?[]> ToRow,
            Func<SqlDataReader, T> FromRow);
    }
}
