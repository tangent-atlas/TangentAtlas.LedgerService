// <copyright file="SqlPlayMoneyStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Storage
{
    using System;
    using System.Collections.Generic;
    using System.Data;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.SqlClient;
    using TangentAtlas.PlayMoney.Service.Market;
    using TangentAtlas.PlayMoney.Storage;

    /// <summary>
    /// The Brokerage's books in its own SQL database.  A save is one database transaction: each changed row is updated, and
    /// inserted when there was none (no MERGE).  Rows go one statement at a time for now; table-valued parameters come with the
    /// close's load test.
    /// </summary>
    /// <param name="connectionString">The database.</param>
    public sealed class SqlPlayMoneyStore(string connectionString) : IPlayMoneyStore, IPlayMoneyHistory
    {
        /// <inheritdoc/>
        public async Task<DateOnly?> GetLastDayAsync(CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand("SELECT MAX([Day]) FROM [DailyClose]", connection);
            return await command.ExecuteScalarAsync(cancellationToken) is DateTime day ? DateOnly.FromDateTime(day) : null;
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyDictionary<string, double>> GetDailyVolatilitiesAsync(DateOnly since, CancellationToken cancellationToken)
        {
            const string Sql = """
                SELECT SecurityId, STDEV(r) FROM (
                    SELECT SecurityId, LOG([Close] / LAG([Close]) OVER (PARTITION BY SecurityId ORDER BY [Day])) AS r
                    FROM [DailyClose] WHERE [Day] >= @Since AND [Close] > 0) AS returns
                WHERE r IS NOT NULL AND ABS(r) < LOG(1.4)
                GROUP BY SecurityId HAVING COUNT(*) >= 20
                """;
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(Sql, connection);
            command.Parameters.Add("@Since", SqlDbType.Date).Value = since.ToDateTime(TimeOnly.MinValue);
            var volatilities = new Dictionary<string, double>(StringComparer.Ordinal);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (!reader.IsDBNull(1))
                {
                    volatilities[reader.GetString(0)] = reader.GetDouble(1);
                }
            }

            return volatilities;
        }

        /// <inheritdoc/>
        public async Task<IReadOnlyDictionary<string, double>> GetDollarVolumesAsync(DateOnly since, CancellationToken cancellationToken)
        {
            const string Sql = """
                SELECT SecurityId, AVG(CAST([Close] AS float) * [Volume]) FROM [DailyClose]
                WHERE [Day] >= @Since AND [Volume] IS NOT NULL
                GROUP BY SecurityId
                """;
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand(Sql, connection);
            command.Parameters.Add("@Since", SqlDbType.Date).Value = since.ToDateTime(TimeOnly.MinValue);
            var volumes = new Dictionary<string, double>(StringComparer.Ordinal);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (!reader.IsDBNull(1))
                {
                    volumes[reader.GetString(0)] = reader.GetDouble(1);
                }
            }

            return volumes;
        }

        /// <inheritdoc/>
        public async Task<PlayMoneySnapshot> LoadAsync(CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            return new PlayMoneySnapshot(
                await ReadAsync(connection, "SELECT SecurityId, Symbol, Name, Kind, Exchange, Currency FROM [Security]", r => new SecurityRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt32(3), r.GetString(4), r.GetString(5)), cancellationToken),
                await ReadAsync(connection, "SELECT SecurityId, Last, [Close], [Time] FROM [Price]", r => new PriceRow(r.GetString(0), r.GetDecimal(1), r.IsDBNull(2) ? null : r.GetDecimal(2), r.GetDateTimeOffset(3)), cancellationToken),
                await ReadAsync(connection, "SELECT CustomerId, CustomerKey, TokenHash FROM [Customer]", r => new CustomerRow(r.GetString(0), r.GetString(1), r.GetString(2)), cancellationToken),
                await ReadAsync(connection, "SELECT AccountNumber, Name, CustomerId, Cash, IsMargin, MarginLimit FROM [Account]", r => new AccountRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetDecimal(3), r.GetBoolean(4), r.GetDecimal(5)), cancellationToken),
                await ReadAsync(connection, "SELECT AccountNumber, SecurityId, Quantity FROM [Position] WHERE Quantity <> 0", r => new PositionRow(r.GetString(0), r.GetString(1), r.GetDecimal(2)), cancellationToken),
                await ReadAsync(connection, "SELECT OrderId, AccountNumber, ClientOrderId, SecurityId, Side, Quantity, [Type], Duration, Status, EnteredAt, Reason, FillPartly FROM [Order]", r => new OrderRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetDecimal(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetDateTimeOffset(9), r.IsDBNull(10) ? null : r.GetString(10), r.GetBoolean(11)), cancellationToken),
                await ReadAsync(connection, "SELECT ExecutionId, OrderId, Quantity, Price, [Time] FROM [Execution]", r => new ExecutionRow(r.GetString(0), r.GetString(1), r.GetDecimal(2), r.GetDecimal(3), r.GetDateTimeOffset(4)), cancellationToken),
                await ReadAsync(connection, "SELECT TransactionId, AccountNumber, Kind, TradeDate, SettlementDate, SecurityId, Quantity, Amount, Fees, OrderId, Description, [Time], RequestKey FROM [Transaction]", r => new TransactionRow(r.GetString(0), r.GetString(1), r.GetInt32(2), DateOnly.FromDateTime(r.GetDateTime(3)), r.IsDBNull(4) ? null : DateOnly.FromDateTime(r.GetDateTime(4)), r.IsDBNull(5) ? null : r.GetString(5), r.GetDecimal(6), r.GetDecimal(7), r.GetDecimal(8), r.IsDBNull(9) ? null : r.GetString(9), r.GetString(10), r.GetDateTimeOffset(11), r.IsDBNull(12) ? null : r.GetString(12)), cancellationToken),
                await ReadAsync(connection, "SELECT Name, Value FROM [Counter]", r => new CounterRow(r.GetString(0), r.GetInt64(1)), cancellationToken));
        }

        /// <inheritdoc/>
        public async Task SaveAsync(PlayMoneySnapshot changes, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(changes);
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
            var writer = new Writer(connection, transaction);
            foreach (var r in changes.Securities)
            {
                await writer.UpsertAsync("Security", ["SecurityId"], [r.SecurityId], ["Symbol", "Name", "Kind", "Exchange", "Currency"], [r.Symbol, r.Name, r.Kind, r.Exchange, r.Currency], cancellationToken);
            }

            foreach (var r in changes.Prices)
            {
                await writer.UpsertAsync("Price", ["SecurityId"], [r.SecurityId], ["Last", "Close", "Time"], [r.Last, r.Close, r.Time], cancellationToken);
            }

            foreach (var r in changes.Customers)
            {
                await writer.UpsertAsync("Customer", ["CustomerId"], [r.CustomerId], ["CustomerKey", "TokenHash"], [r.CustomerKey, r.TokenHash], cancellationToken);
            }

            foreach (var r in changes.Accounts)
            {
                await writer.UpsertAsync("Account", ["AccountNumber"], [r.AccountNumber], ["Name", "CustomerId", "Cash", "IsMargin", "MarginLimit"], [r.Name, r.CustomerId, r.Cash, r.IsMargin, r.MarginLimit], cancellationToken);
            }

            foreach (var r in changes.Positions)
            {
                await writer.UpsertAsync("Position", ["AccountNumber", "SecurityId"], [r.AccountNumber, r.SecurityId], ["Quantity"], [r.Quantity], cancellationToken);
            }

            foreach (var r in changes.Orders)
            {
                await writer.UpsertAsync("Order", ["OrderId"], [r.OrderId], ["AccountNumber", "ClientOrderId", "SecurityId", "Side", "Quantity", "Type", "Duration", "Status", "EnteredAt", "Reason", "FillPartly"], [r.AccountNumber, r.ClientOrderId, r.SecurityId, r.Side, r.Quantity, r.Type, r.Duration, r.Status, r.EnteredAt, r.Reason, r.FillPartly], cancellationToken);
            }

            foreach (var r in changes.Executions)
            {
                await writer.UpsertAsync("Execution", ["ExecutionId"], [r.ExecutionId], ["OrderId", "Quantity", "Price", "Time"], [r.OrderId, r.Quantity, r.Price, r.Time], cancellationToken);
            }

            foreach (var r in changes.Transactions)
            {
                await writer.UpsertAsync("Transaction", ["TransactionId"], [r.TransactionId], ["AccountNumber", "Kind", "TradeDate", "SettlementDate", "SecurityId", "Quantity", "Amount", "Fees", "OrderId", "Description", "Time", "RequestKey"], [r.AccountNumber, r.Kind, r.TradeDate, r.SettlementDate, r.SecurityId, r.Quantity, r.Amount, r.Fees, r.OrderId, r.Description, r.Time, r.RequestKey], cancellationToken);
            }

            foreach (var r in changes.Counters)
            {
                await writer.UpsertAsync("Counter", ["Name"], [r.Name], ["Value"], [r.Value], cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        /// <inheritdoc/>
        public async Task SaveClosesAsync(IEnumerable<DailyCloseRow> closes, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(closes);
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(cancellationToken);
            var writer = new Writer(connection, transaction);
            foreach (var r in closes)
            {
                await writer.UpsertAsync("DailyClose", ["SecurityId", "Day"], [r.SecurityId, r.Day], ["Close", "Volume"], [r.Close, r.Volume], cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        /// <summary>Loads a security's daily closes since a day, oldest first.</summary>
        /// <param name="securityId">The security.</param>
        /// <param name="since">The first day.</param>
        /// <param name="cancellationToken">Cancels the load.</param>
        /// <returns>The closes.</returns>
        public async Task<IReadOnlyList<DailyCloseRow>> LoadClosesAsync(string securityId, DateOnly since, CancellationToken cancellationToken)
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken);
            await using var command = new SqlCommand("SELECT SecurityId, [Day], [Close] FROM [DailyClose] WHERE SecurityId = @SecurityId AND [Day] >= @Since ORDER BY [Day]", connection);
            command.Parameters.AddWithValue("@SecurityId", securityId);
            command.Parameters.Add("@Since", SqlDbType.Date).Value = since.ToDateTime(TimeOnly.MinValue);
            var rows = new List<DailyCloseRow>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(new DailyCloseRow(reader.GetString(0), DateOnly.FromDateTime(reader.GetDateTime(1)), reader.GetDecimal(2)));
            }

            return rows;
        }

        private static async Task<List<T>> ReadAsync<T>(SqlConnection connection, string sql, Func<SqlDataReader, T> read, CancellationToken cancellationToken)
        {
            await using var command = new SqlCommand(sql, connection);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = new List<T>();
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(read(reader));
            }

            return rows;
        }

        private sealed class Writer(SqlConnection connection, SqlTransaction transaction)
        {
            private readonly Dictionary<string, string> statements = new(StringComparer.Ordinal);

            public async Task UpsertAsync(string table, string[] keys, object?[] keyValues, string[] columns, object?[] values, CancellationToken cancellationToken)
            {
                if (!this.statements.TryGetValue(table, out var sql))
                {
                    var set = string.Join(", ", Array.ConvertAll(columns, c => $"[{c}] = @{c}"));
                    var where = string.Join(" AND ", Array.ConvertAll(keys, k => $"[{k}] = @{k}"));
                    string[] all = [.. keys, .. columns];
                    sql = $"UPDATE [{table}] SET {set} WHERE {where}; IF @@ROWCOUNT = 0 INSERT INTO [{table}] ({string.Join(", ", Array.ConvertAll(all, c => $"[{c}]"))}) VALUES ({string.Join(", ", Array.ConvertAll(all, c => "@" + c))});";
                    this.statements.Add(table, sql);
                }

                await using var command = new SqlCommand(sql, connection, transaction);
                for (var i = 0; i < keys.Length; i++)
                {
                    command.Parameters.Add(Parameter(keys[i], keyValues[i]));
                }

                for (var i = 0; i < columns.Length; i++)
                {
                    command.Parameters.Add(Parameter(columns[i], values[i]));
                }

                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            private static SqlParameter Parameter(string name, object? value) => value switch
            {
                DateOnly day => new SqlParameter("@" + name, SqlDbType.Date) { Value = day.ToDateTime(TimeOnly.MinValue) },
                decimal number => new SqlParameter("@" + name, SqlDbType.Decimal) { Precision = 28, Scale = 10, Value = number },
                string text => new SqlParameter("@" + name, SqlDbType.NVarChar, Math.Max(text.Length, 1)) { Value = text },
                null => new SqlParameter("@" + name, DBNull.Value),
                _ => new SqlParameter("@" + name, value),
            };
        }
    }
}
