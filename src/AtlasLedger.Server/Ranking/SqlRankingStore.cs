// <copyright file="SqlRankingStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.SqlClient;

    /// <summary>
    /// The rankings in the market database (<c>market.Ranking</c>, created by the schema's migrations).  A day is written
    /// whole in one transaction: its old rows deleted, its new ones bulk-copied, so a ranking rebuilt by a corrected method
    /// replaces the old one and never mixes with it.
    /// </summary>
    public sealed class SqlRankingStore : IRankingStore
    {
        private readonly string connectionString;

        /// <summary>Initializes a new instance of the <see cref="SqlRankingStore"/> class.</summary>
        /// <param name="connectionString">The ledger database's connection string.</param>
        public SqlRankingStore(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            this.connectionString = connectionString;
        }

        /// <inheritdoc/>
        public async Task SaveAsync(string indexCode, StoredRanking ranking, CancellationToken cancellationToken)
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

        /// <inheritdoc/>
        public async Task<IReadOnlyList<StoredRanking>> ReadAsync(string indexCode, CancellationToken cancellationToken)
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

        private static string Cut(string text, int length) => text.Length <= length ? text : text[..length];
    }
}
