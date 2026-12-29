// <copyright file="ClosedItems.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>

namespace AtlasLedger.LoadTest;

using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using AtlasLedger.Model;
using Microsoft.Data.SqlClient;

/// <summary>
/// Purges what one tenant has closed.  A delete on the website only closes a portfolio, account or chart: its rows and its
/// events stay.  This deletes them from the database: every closed node with its rows, the models no remaining portfolio
/// uses, the events of the closed accounts, and those accounts at the Play Money Brokerage.  Everything else stays.
/// </summary>
/// <remarks>
/// Each database is changed in one transaction, and only if nothing left behind would name what is deleted: otherwise it
/// says what does, and deletes nothing.  Like <see cref="LoadTestDatabase"/>, the ledger and the Brokerage must be stopped
/// first, because they hold everything in memory.
/// </remarks>
public static partial class ClosedItems
{
    // Where each kind of row keeps the node, model or asset it belongs to.
    private static readonly (string Table, string Column)[] Owners =
    [
        ("Symbol", "NodeId"), ("Favorite", "NodeId"), ("Alert", "NodeId"), ("Edge", "ChildNodeId"), ("ChartMember", "ChartId"), ("ChartMember", "NodeId"), ("Chart", "ChartId"),
        ("TradeAllocation", "AccountId"), ("Brokerage", "AccountId"), ("Account", "AccountId"), ("Restriction", "PortfolioId"), ("PortfolioRun", "PortfolioId"), ("Portfolio", "PortfolioId"),
        ("Weight", "ModelId"), ("IndexModel", "ModelId"), ("CustomListMember", "ModelId"), ("CustomListModel", "ModelId"), ("Model", "ModelId"),
        ("Equity", "AssetId"), ("Fund", "AssetId"), ("Asset", "AssetId"), ("Node", "NodeId"),
    ];

    /// <summary>Purges a tenant's closed items, or counts them.</summary>
    /// <param name="ledger">The ledger's database.</param>
    /// <param name="playMoney">The Brokerage's database; null to leave the Brokerage alone.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="assets">Stocks or funds, added by hand, to delete too.</param>
    /// <param name="dryRun">True to say what would be deleted and delete nothing.</param>
    /// <param name="output">Where to report.</param>
    /// <returns>A task that completes when it is done.</returns>
    /// <exception cref="InvalidOperationException">Something that stays names something that would go: nothing was deleted.</exception>
    public static async Task PurgeAsync(string ledger, string? playMoney, Guid tenant, IReadOnlyCollection<Guid> assets, bool dryRun, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(assets);
        ArgumentNullException.ThrowIfNull(output);
        await using var connection = new SqlConnection(ledger);
        await connection.OpenAsync();
        await using var transaction = await BeginAsync(connection, dryRun);
        var closed = await ReadAsync(connection, transaction, $"SELECT NodeId, DisplayName, NodeType FROM dbo.Node WHERE TenantId = @tenant AND NodeStatus = {(int)NodeStatus.Closed} AND NodeType IN ({(int)NodeType.Portfolio}, {(int)NodeType.Account}, {(int)NodeType.Chart}) ORDER BY NodeType, DisplayName;", tenant, row => (Id: row.GetGuid(0), Name: row.GetString(1), Type: (NodeType)row.GetInt32(2)));
        var named = await ReadAsync(connection, transaction, $"SELECT NodeId, DisplayName FROM dbo.Node WHERE TenantId = @tenant AND NodeType = {(int)NodeType.Asset};", tenant, row => (Id: row.GetGuid(0), Name: row.GetString(1)));
        named.RemoveAll(asset => !assets.Contains(asset.Id));
        if (closed.Count == 0 && named.Count == 0)
        {
            output.WriteLine($"{connection.DataSource}/{connection.Database}: tenant {tenant} has nothing closed.  Nothing to delete.");
            return;
        }

        // A model goes with the last portfolio that used it.
        var gone = closed.Select(node => node.Id).ToHashSet();
        var used = await ReadAsync(connection, transaction, "SELECT PortfolioId, ModelId FROM dbo.Portfolio WHERE TenantId = @tenant AND ModelId IS NOT NULL;", tenant, row => (Portfolio: row.GetGuid(0), Model: row.GetGuid(1)));
        var kept = used.Where(item => !gone.Contains(item.Portfolio)).Select(item => item.Model).ToHashSet();
        var models = await ReadAsync(connection, transaction, "SELECT ModelId, Name FROM dbo.Model WHERE TenantId = @tenant ORDER BY Name;", tenant, row => (Id: row.GetGuid(0), Name: row.GetString(1)));
        models.RemoveAll(model => kept.Contains(model.Id));

        output.WriteLine($"{connection.DataSource}/{connection.Database}, tenant {tenant}:");
        foreach (var group in closed.GroupBy(node => node.Type))
        {
            output.WriteLine($"  {group.Count()} closed {group.Key} item(s): {string.Join(", ", group.Select(node => node.Name))}");
        }

        output.WriteLine($"  {models.Count} model(s) no remaining portfolio uses: {string.Join(", ", models.Select(model => model.Name))}");
        output.WriteLine($"  {named.Count} securit(ies) named: {string.Join(", ", named.Select(asset => $"{asset.Name} {asset.Id}"))}");

        gone.UnionWith(models.Select(model => model.Id));
        gone.UnionWith(named.Select(asset => asset.Id));
        var stays = (await ReadAsync(connection, transaction, $"SELECT NodeId, DisplayName FROM dbo.Node WHERE TenantId = @tenant AND NodeType IN ({(int)NodeType.Portfolio}, {(int)NodeType.Account}, {(int)NodeType.Chart});", tenant, row => (Id: row.GetGuid(0), Name: row.GetString(1)))).Where(node => !gone.Contains(node.Id)).ToDictionary(node => node.Id, node => node.Name);
        var events = await EventsAsync(connection, transaction, tenant, gone, stays);
        await using (var create = new SqlCommand("CREATE TABLE #Gone (Id uniqueidentifier NOT NULL PRIMARY KEY); CREATE TABLE #Events (Id uniqueidentifier NOT NULL PRIMARY KEY);", connection, transaction))
        {
            await create.ExecuteNonQueryAsync();
        }

        await InsertAsync(connection, transaction, "#Gone", gone);
        await InsertAsync(connection, transaction, "#Events", events);

        // The Brokerage's accounts are known by the numbers the ledger keeps: read before their rows go.
        var numbers = await ReadAsync(connection, transaction, "SELECT ExternalAccountId, CAST(CASE WHEN AccountId IN (SELECT Id FROM #Gone) THEN 1 ELSE 0 END AS bit) FROM dbo.Account WHERE TenantId = @tenant AND ExternalAccountId IS NOT NULL;", tenant, row => (Number: row.GetString(0), IsGone: row.GetBoolean(1)));
        var total = 0;
        foreach (var (table, sql) in Owners.Select(owner => (owner.Table, Sql: $"DELETE FROM dbo.[{owner.Table}] WHERE TenantId = @tenant AND [{owner.Column}] IN (SELECT Id FROM #Gone);")).Append(("Event", "DELETE FROM dbo.[Event] WHERE TenantId = @tenant AND EventId IN (SELECT Id FROM #Events);")))
        {
            await using var delete = new SqlCommand(sql, connection, transaction) { CommandTimeout = 0 };
            delete.Parameters.Add(new SqlParameter("@tenant", SqlDbType.UniqueIdentifier) { Value = tenant });
            var rows = await delete.ExecuteNonQueryAsync();
            total += rows;
            if (rows > 0)
            {
                output.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-28} {1,12:#,0} row(s)", table, rows));
            }
        }

        // The rows are deleted in the transaction even on a dry run, which is then rolled back: so what is left is checked too.
        await RefuseLeftoversAsync(connection, transaction);
        if (playMoney is not null)
        {
            var doomed = numbers.Where(item => item.IsGone).Select(item => item.Number).ToHashSet(StringComparer.Ordinal);
            if (numbers.FirstOrDefault(item => !item.IsGone && doomed.Contains(item.Number)) is { Number: { } shared })
            {
                throw new InvalidOperationException($"account number {shared} belongs to an open account too.");
            }

            // First, so a failure after it can be run again: the ledger still knows the numbers.
            await PurgePlayMoneyAsync(playMoney, tenant, doomed, dryRun, output);
        }

        if (dryRun)
        {
            await transaction.RollbackAsync();
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "Would delete {0:#,0} row(s) from the ledger.  Nothing was deleted (--dry-run).", total));
        }
        else
        {
            await transaction.CommitAsync();
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "Deleted {0:#,0} row(s) from the ledger.", total));
        }
    }

    // The events that name what goes, and the rest of their orders and transactions.
    private static async Task<HashSet<Guid>> EventsAsync(SqlConnection connection, SqlTransaction transaction, Guid tenant, HashSet<Guid> gone, Dictionary<Guid, string> stays)
    {
        var events = await ReadAsync(connection, transaction, "SELECT EventId, TransactionId, CorrelationId, CausationId, Payload FROM dbo.[Event] WHERE TenantId = @tenant;", tenant, row =>
        {
            var payload = row.GetString(4);
            var links = new HashSet<Guid> { row.GetGuid(0) };
            links.UnionWith(Enumerable.Range(1, 3).Where(column => !row.IsDBNull(column)).Select(row.GetGuid));
            links.UnionWith(Order().Matches(payload).Select(match => Guid.Parse(match.Groups[1].Value)));
            return (Id: row.GetGuid(0), Links: links, Names: Identifier().Matches(payload).Select(match => Guid.Parse(match.Value)).ToHashSet());
        });
        var found = events.Where(item => item.Names.Overlaps(gone)).Select(item => item.Id).ToHashSet();
        var linked = new HashSet<Guid>();
        for (var before = -1; before != found.Count;)
        {
            before = found.Count;
            linked.UnionWith(events.Where(item => found.Contains(item.Id)).SelectMany(item => item.Links));
            found.UnionWith(events.Where(item => item.Links.Overlaps(linked)).Select(item => item.Id));
        }

        foreach (var item in events.Where(item => found.Contains(item.Id)))
        {
            if (item.Names.FirstOrDefault(stays.ContainsKey) is var open && open != Guid.Empty)
            {
                throw new InvalidOperationException($"event {item.Id} belongs to what is closed and names {stays[open]}, which stays.");
            }
        }

        return found;
    }

    // Nothing that stays may name what goes, in any table's key or reference.
    private static async Task RefuseLeftoversAsync(SqlConnection connection, SqlTransaction transaction)
    {
        const string sql = """
            SELECT QUOTENAME(c.TABLE_SCHEMA) + '.' + QUOTENAME(c.TABLE_NAME), QUOTENAME(c.COLUMN_NAME)
            FROM INFORMATION_SCHEMA.COLUMNS c
            JOIN INFORMATION_SCHEMA.TABLES t ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
            WHERE c.DATA_TYPE = 'uniqueidentifier' AND c.COLUMN_NAME <> 'TenantId' AND t.TABLE_TYPE = 'BASE TABLE';
            """;
        foreach (var (table, column) in await ReadAsync(connection, transaction, sql, null, row => (row.GetString(0), row.GetString(1))))
        {
            await using var count = new SqlCommand($"SELECT COUNT(*) FROM {table} WHERE {column} IN (SELECT Id FROM #Gone UNION SELECT Id FROM #Events);", connection, transaction) { CommandTimeout = 0 };
            if ((int)(await count.ExecuteScalarAsync() ?? 0) is var rows and > 0)
            {
                throw new InvalidOperationException($"{rows} row(s) of {table} that would stay name, in {column}, something that would go.");
            }
        }
    }

    private static async Task PurgePlayMoneyAsync(string connectionString, Guid tenant, IReadOnlyCollection<string> numbers, bool dryRun, TextWriter output)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var transaction = await BeginAsync(connection, dryRun);
        await using (var create = new SqlCommand("CREATE TABLE #Accounts (AccountNumber nvarchar(64) NOT NULL PRIMARY KEY);", connection, transaction))
        {
            await create.ExecuteNonQueryAsync();
        }

        // Only this tenant's own customer's accounts.
        foreach (var number in numbers)
        {
            await using var insert = new SqlCommand("INSERT INTO #Accounts SELECT a.AccountNumber FROM [Account] a JOIN [Customer] c ON c.CustomerId = a.CustomerId WHERE a.AccountNumber = @number AND c.CustomerKey = @key;", connection, transaction);
            insert.Parameters.Add(new SqlParameter("@number", SqlDbType.NVarChar, 64) { Value = number });
            insert.Parameters.Add(new SqlParameter("@key", SqlDbType.NVarChar, 400) { Value = tenant.ToString("N", CultureInfo.InvariantCulture) });
            await insert.ExecuteNonQueryAsync();
        }

        output.WriteLine($"{connection.DataSource}/{connection.Database}, the same accounts at the Brokerage:");
        const string Accounts = "AccountNumber IN (SELECT AccountNumber FROM #Accounts)";
        foreach (var (table, where) in new[] { ("Execution", $"OrderId IN (SELECT OrderId FROM [Order] WHERE {Accounts})"), ("Transaction", Accounts), ("Order", Accounts), ("Position", Accounts), ("Account", Accounts) })
        {
            await using var delete = new SqlCommand($"DELETE FROM [{table}] WHERE {where};", connection, transaction) { CommandTimeout = 0 };
            output.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-28} {1,12:#,0} row(s)", table, await delete.ExecuteNonQueryAsync()));
        }

        await (dryRun ? transaction.RollbackAsync() : transaction.CommitAsync());
    }

    // A dry run may meet a running ledger: it reads a snapshot where the database allows one (Azure SQL does), so that it
    // locks nothing the ledger writes.
    private static async Task<SqlTransaction> BeginAsync(SqlConnection connection, bool dryRun)
    {
        await using var allows = new SqlCommand("SELECT snapshot_isolation_state FROM sys.databases WHERE database_id = DB_ID();", connection);
        var snapshot = dryRun && await allows.ExecuteScalarAsync() is byte and 1;
        return (SqlTransaction)await connection.BeginTransactionAsync(snapshot ? IsolationLevel.Snapshot : IsolationLevel.Serializable);
    }

    private static async Task InsertAsync(SqlConnection connection, SqlTransaction transaction, string table, IEnumerable<Guid> ids)
    {
        using var rows = new DataTable();
        rows.Columns.Add("Id", typeof(Guid));
        foreach (var id in ids)
        {
            rows.Rows.Add(id);
        }

        using var copy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, transaction) { DestinationTableName = table };
        await copy.WriteToServerAsync(rows);
    }

    private static async Task<List<T>> ReadAsync<T>(SqlConnection connection, SqlTransaction transaction, string sql, Guid? tenant, Func<SqlDataReader, T> read)
    {
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 0 };
        if (tenant is { } id)
        {
            command.Parameters.Add(new SqlParameter("@tenant", SqlDbType.UniqueIdentifier) { Value = id });
        }

        await using var reader = await command.ExecuteReaderAsync();
        var found = new List<T>();
        while (await reader.ReadAsync())
        {
            found.Add(read(reader));
        }

        return found;
    }

    [GeneratedRegex("[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex Identifier();

    [GeneratedRegex("\"(?:brokerOrderId|orderId)\"\\s*:\\s*\"([0-9a-fA-F-]{36})\"", RegexOptions.IgnoreCase)]
    private static partial Regex Order();
}
