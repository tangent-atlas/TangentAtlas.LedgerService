// <copyright file="PlayMoneyTestDatabase.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Globalization;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.SqlClient;
    using Xunit;

    /// <summary>A throwaway database for the Brokerage's database tests, dropped afterwards.  Skips the test with no SQL Server.</summary>
    internal sealed class PlayMoneyTestDatabase : IAsyncDisposable
    {
        /// <summary>The variable naming the SQL Server to use (a connection string without a database).</summary>
        public const string ServerVariable = "BELLEROPHON_SQL_SERVER";

        private const string LocalDb = "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";
        private readonly string server;

        private PlayMoneyTestDatabase(string server, string name)
        {
            this.server = server;
            this.Name = name;
            this.ConnectionString = new SqlConnectionStringBuilder(server) { InitialCatalog = name }.ConnectionString;
        }

        /// <summary>Gets the database's name.</summary>
        public string Name { get; }

        /// <summary>Gets its connection string.</summary>
        public string ConnectionString { get; }

        /// <summary>Creates an empty database (the Brokerage migrates it when it starts).</summary>
        /// <param name="cancellationToken">Cancels the creation.</param>
        /// <returns>The database.</returns>
        public static async Task<PlayMoneyTestDatabase> CreateAsync(CancellationToken cancellationToken)
        {
            var server = Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } configured
                ? configured
                : OperatingSystem.IsWindows() ? LocalDb : null;
            if (server is null)
            {
                Assert.Skip($"No SQL Server for the database tests: set {ServerVariable}.");
            }

            var name = "PlayMoneyTest_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N")[..8];
            try
            {
                await using var connection = new SqlConnection(new SqlConnectionStringBuilder(server) { InitialCatalog = "master", ConnectTimeout = 60 }.ConnectionString);
                await connection.OpenAsync(cancellationToken);
                await using var command = new SqlCommand($"CREATE DATABASE [{name}];", connection);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (SqlException exception)
            {
                Assert.Skip($"SQL Server could not be reached for the database tests ({exception.Message}).");
            }

            return new PlayMoneyTestDatabase(server, name);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            SqlConnection.ClearAllPools();
            await using var connection = new SqlConnection(new SqlConnectionStringBuilder(this.server) { InitialCatalog = "master" }.ConnectionString);
            await connection.OpenAsync();
            await using var command = new SqlCommand($"IF DB_ID(N'{this.Name}') IS NOT NULL BEGIN ALTER DATABASE [{this.Name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{this.Name}]; END", connection);
            await command.ExecuteNonQueryAsync();
        }
    }
}
