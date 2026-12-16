// <copyright file="SqlRankingStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.SqlClient;

    /// <summary>
    /// The rankings in the market database (<c>market.Ranking</c>, created by the schema's migrations).  A day is written
    /// whole in one transaction: its old rows deleted, its new ones bulk-copied, so a ranking rebuilt by a corrected method
    /// replaces the old one and never mixes with it.  Azure SQL's serverless database pauses when idle and answers "not
    /// currently available" while it wakes (up to about a minute), so each read and write is tried again on Azure's
    /// transient errors, every <see cref="RetryDelay"/> for up to <see cref="Attempts"/> tries (December 2: the first
    /// production run lost its first write to a waking database).
    /// </summary>
    public sealed class SqlRankingStore : IRankingStore
    {
        /// <summary>The most tries of one read or write: 12, 15 seconds apart, so about 3 minutes.</summary>
        public const int Attempts = 12;

        /// <summary>The wait between tries.</summary>
        public static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(15);

        /// <summary>
        /// Azure SQL's transient errors, worth trying again: a database not available or waking (40613, 40197, 40501,
        /// 40540, 49918, 49919, 49920, 4221, 10928, 10929, 42108, 42109), and a connection that couldn't open (233, 10053,
        /// 10054, 10060, -2 a timeout).
        /// </summary>
        private static readonly HashSet<int> TransientErrors = [40613, 40197, 40501, 40540, 49918, 49919, 49920, 4221, 10928, 10929, 42108, 42109, 233, 10053, 10054, 10060, -2];

        private readonly string connectionString;

        /// <summary>Initializes a new instance of the <see cref="SqlRankingStore"/> class.</summary>
        /// <param name="connectionString">The ledger database's connection string.</param>
        public SqlRankingStore(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            this.connectionString = connectionString;
        }

        /// <summary>Whether a SQL error number is one of Azure's transient errors, worth trying again.</summary>
        /// <param name="number">The error's number.</param>
        /// <returns>True if it is.</returns>
        public static bool IsTransient(int number) => TransientErrors.Contains(number);

        /// <inheritdoc/>
        public Task SaveAsync(string indexCode, StoredRanking ranking, CancellationToken cancellationToken) =>
            WithRetriesAsync(
                async () =>
                {
                    await this.SaveOnceAsync(indexCode, ranking, cancellationToken).ConfigureAwait(false);
                    return true;
                },
                RetryDelay,
                cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<StoredRanking>> ReadAsync(string indexCode, CancellationToken cancellationToken) =>
            WithRetriesAsync(() => this.ReadOnceAsync(indexCode, cancellationToken), RetryDelay, cancellationToken);

        /// <inheritdoc/>
        public Task<IReadOnlyList<string>> ReadIndexCodesAsync(CancellationToken cancellationToken) =>
            WithRetriesAsync(() => this.ReadIndexCodesOnceAsync(cancellationToken), RetryDelay, cancellationToken);

        /// <summary>Runs a database step, trying it again on a transient error.</summary>
        /// <typeparam name="T">What it returns.</typeparam>
        /// <param name="step">The step, run whole each try (its own connection and transaction).</param>
        /// <param name="delay">The wait between tries.</param>
        /// <param name="cancellationToken">Cancels the waits.</param>
        /// <returns>What the step returns.</returns>
        internal static async Task<T> WithRetriesAsync<T>(Func<Task<T>> step, TimeSpan delay, CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    return await step().ConfigureAwait(false);
                }
                catch (SqlException exception) when (attempt < Attempts && exception.Errors.Cast<SqlError>().Any(error => IsTransient(error.Number)))
                {
                    Console.WriteLine($"   The database isn't answering yet ({exception.Number}); trying again in {delay.TotalSeconds:0} seconds ({attempt} of {Attempts - 1}).");
                    await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];

        private async Task SaveOnceAsync(string indexCode, StoredRanking ranking, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(ranking);
            var table = new DataTable();
            table.Columns.Add("IndexCode", typeof(string));
            table.Columns.Add("RankingDay", typeof(DateTime));
            table.Columns.Add("Rank", typeof(int));
            table.Columns.Add("TradingDay", typeof(DateTime));
            table.Columns.Add("Code", typeof(string));
            table.Columns.Add("Cik", typeof(string));
            table.Columns.Add("Name", typeof(string));
            table.Columns.Add("Exchange", typeof(string));
            table.Columns.Add("MarketValue", typeof(decimal));
            foreach (var company in ranking.Companies)
            {
                table.Rows.Add(indexCode, ranking.RankingDay.ToDateTime(TimeOnly.MinValue), company.Rank, ranking.TradingDay.ToDateTime(TimeOnly.MinValue), company.Code, company.Cik, Cut(company.Name, 200), company.Exchange, Math.Round(company.MarketValue, 2));
            }

            await using var connection = new SqlConnection(this.connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            await using (var delete = new SqlCommand("DELETE FROM market.Ranking WHERE IndexCode = @index AND RankingDay = @day;", connection, transaction))
            {
                delete.Parameters.Add("@index", SqlDbType.NVarChar, 16).Value = indexCode;
                delete.Parameters.Add("@day", SqlDbType.Date).Value = ranking.RankingDay.ToDateTime(TimeOnly.MinValue);
                await delete.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            using (var copy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = "market.Ranking" })
            {
                foreach (DataColumn column in table.Columns)
                {
                    copy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
                }

                await copy.WriteToServerAsync(table, cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        private async Task<IReadOnlyList<string>> ReadIndexCodesOnceAsync(CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(this.connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new SqlCommand("SELECT DISTINCT IndexCode FROM market.Ranking;", connection);
            var codes = new List<string>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                codes.Add(reader.GetString(0));
            }

            return [.. codes.Order(StringComparer.Ordinal)];
        }

        private async Task<IReadOnlyList<StoredRanking>> ReadOnceAsync(string indexCode, CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(this.connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var command = new SqlCommand("SELECT RankingDay, TradingDay, [Rank], Code, Cik, [Name], Exchange, MarketValue FROM market.Ranking WHERE IndexCode = @index ORDER BY RankingDay, [Rank];", connection);
            command.Parameters.Add("@index", SqlDbType.NVarChar, 16).Value = indexCode;
            var rankings = new List<StoredRanking>();
            List<RankingEntry>? companies = null;
            (DateOnly Ranking, DateOnly Trading)? current = null;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                var day = DateOnly.FromDateTime(reader.GetDateTime(0));
                if (current?.Ranking != day)
                {
                    if (current is { } done)
                    {
                        rankings.Add(new StoredRanking(done.Ranking, done.Trading, companies!));
                    }

                    current = (day, DateOnly.FromDateTime(reader.GetDateTime(1)));
                    companies = [];
                }

                companies!.Add(new RankingEntry(reader.GetInt32(2), reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetDecimal(7)));
            }

            if (current is { } last)
            {
                rankings.Add(new StoredRanking(last.Ranking, last.Trading, companies!));
            }

            return rankings;
        }
    }
}
