// <copyright file="PlayMoneyDatabase.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>

namespace AtlasLedger.LoadTest;

using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

/// <summary>
/// Deletes the Play Money Brokerage's customers that tenants opened: each customer (its key is the tenant's ID, as the
/// ledger opens it), its accounts, their positions, orders, executions and transactions, in one transaction.  The
/// securities, prices, closes and counters are the Brokerage's own and stay.  Other customers are not touched.
/// </summary>
/// <remarks>
/// The Brokerage must be stopped first, as the ledger must be for <see cref="LoadTestDatabase"/>: it holds its book in
/// memory from startup and would go on serving (and write back) what the database no longer has.
/// </remarks>
public static class PlayMoneyDatabase
{
    /// <summary>
    /// Deletes the customers of tenants from the Brokerage's database.
    /// </summary>
    /// <param name="connectionString">The Brokerage's database.</param>
    /// <param name="tenants">The tenants whose customers to delete.</param>
    /// <param name="everyCustomer">True to delete every customer instead.</param>
    /// <param name="dryRun">True to count what would be deleted and delete nothing.</param>
    /// <param name="output">Where to report.</param>
    /// <returns>The number of customers deleted (or that would be).</returns>
    public static async Task<int> ClearCustomersAsync(string connectionString, IReadOnlyCollection<Guid> tenants, bool everyCustomer, bool dryRun, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(tenants);
        ArgumentNullException.ThrowIfNull(output);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable);
        await ExecuteAsync(connection, transaction, "CREATE TABLE #Doomed (CustomerId nvarchar(64) NOT NULL PRIMARY KEY);");
        if (everyCustomer)
        {
            await ExecuteAsync(connection, transaction, "INSERT INTO #Doomed (CustomerId) SELECT CustomerId FROM [Customer];");
        }
        else
        {
            foreach (var tenant in tenants)
            {
                await using var insert = new SqlCommand("INSERT INTO #Doomed (CustomerId) SELECT CustomerId FROM [Customer] WHERE CustomerKey = @key;", connection, transaction);
                insert.Parameters.Add(new SqlParameter("@key", SqlDbType.NVarChar, 400) { Value = tenant.ToString("N", CultureInfo.InvariantCulture) });
                await insert.ExecuteNonQueryAsync();
            }
        }

        await using (var count = new SqlCommand("SELECT COUNT(*) FROM #Doomed;", connection, transaction))
        {
            var customers = (int)(await count.ExecuteScalarAsync() ?? 0);
            output.WriteLine($"{connection.DataSource}/{connection.Database}: {customers} Play Money customer(s) to delete.");
            if (customers == 0)
            {
                await transaction.RollbackAsync();
                output.WriteLine("Nothing to delete.");
                return 0;
            }
        }

        // Children first: executions hang off orders, the rest off accounts, accounts off customers.
        var accounts = "SELECT AccountNumber FROM [Account] WHERE CustomerId IN (SELECT CustomerId FROM #Doomed)";
        var steps = new (string Table, string Where)[]
        {
            ("[Execution]", $"OrderId IN (SELECT OrderId FROM [Order] WHERE AccountNumber IN ({accounts}))"),
            ("[Transaction]", $"AccountNumber IN ({accounts})"),
            ("[Order]", $"AccountNumber IN ({accounts})"),
            ("[Position]", $"AccountNumber IN ({accounts})"),
            ("[Account]", "CustomerId IN (SELECT CustomerId FROM #Doomed)"),
            ("[Customer]", "CustomerId IN (SELECT CustomerId FROM #Doomed)"),
        };
        var total = 0L;
        var deleted = 0;
        foreach (var (table, where) in steps)
        {
            var sql = dryRun
                ? $"SELECT COUNT_BIG(*) FROM {table} WHERE {where};"
                : $"DELETE FROM {table} WHERE {where}; SELECT CAST(@@ROWCOUNT AS bigint);";
            await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 0 };
            var rows = (long)(await command.ExecuteScalarAsync() ?? 0L);
            total += rows;
            if (table == "[Customer]")
            {
                deleted = (int)rows;
            }

            if (rows > 0)
            {
                output.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-28} {1,12:#,0} row(s)", table, rows));
            }
        }

        if (dryRun)
        {
            await transaction.RollbackAsync();
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "Would delete {0:#,0} row(s) of {1} customer(s). Nothing was deleted (--dry-run).", total, deleted));
        }
        else
        {
            await transaction.CommitAsync();
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "Deleted {0:#,0} row(s) of {1} customer(s).", total, deleted));
        }

        return deleted;
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }
}
