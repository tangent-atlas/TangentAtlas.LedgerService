// <copyright file="SqlPersonDetailsStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Data;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Community;
    using AtlasLedger.Server.Ranking;
    using Microsoft.Data.SqlClient;

    /// <summary>People's details in the ledger's database (the <c>person</c> schema, created by the schema's migrations).</summary>
    public sealed class SqlPersonDetailsStore : IPersonDetailsStore
    {
        /// <summary>Keeps the first; does nothing if there is one already.</summary>
        private const string Insert = """
            INSERT person.Details (Issuer, Subject, Version, Encrypted, ChangedAt) SELECT @issuer, @subject, 1, @encrypted, @now
            WHERE NOT EXISTS (SELECT * FROM person.Details WITH (UPDLOCK, HOLDLOCK) WHERE Issuer = @issuer AND Subject = @subject);
            """;

        /// <summary>Replaces the one a change was made from; does nothing if it is no longer there.</summary>
        private const string Update = "UPDATE person.Details SET Version = Version + 1, Encrypted = @encrypted, ChangedAt = @now WHERE Issuer = @issuer AND Subject = @subject AND Version = @version;";

        /// <summary>The wait before trying again when the database isn't answering: short, because a person is waiting.</summary>
        private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(1);

        private readonly string connectionString;

        /// <summary>Initializes a new instance of the <see cref="SqlPersonDetailsStore"/> class.</summary>
        /// <param name="connectionString">The ledger database's connection string.</param>
        public SqlPersonDetailsStore(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            this.connectionString = connectionString;
        }

        /// <inheritdoc/>
        public Task<(int Version, byte[] Encrypted)?> FindAsync(PersonIdentity person, CancellationToken cancellationToken) =>
            this.RunAsync<(int Version, byte[] Encrypted)?>(
                person,
                "SELECT Version, Encrypted FROM person.Details WHERE Issuer = @issuer AND Subject = @subject;",
                async command =>
                {
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? (reader.GetInt32(0), reader.GetFieldValue<byte[]>(1)) : null;
                },
                cancellationToken);

        /// <inheritdoc/>
        public Task<bool> SaveAsync(PersonIdentity person, int version, byte[] encrypted, DateTimeOffset now, CancellationToken cancellationToken) =>
            this.RunAsync(
                person,
                version == 0 ? Insert : Update,
                async command =>
                {
                    command.Parameters.Add("@version", SqlDbType.Int).Value = version;
                    command.Parameters.Add("@encrypted", SqlDbType.VarBinary, -1).Value = encrypted;
                    command.Parameters.Add("@now", SqlDbType.DateTimeOffset).Value = now;
                    return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false) == 1;
                },
                cancellationToken);

        private Task<T> RunAsync<T>(PersonIdentity person, string sql, Func<SqlCommand, Task<T>> run, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = new SqlConnection(this.connectionString);
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand(sql, connection);
                    command.Parameters.Add("@issuer", SqlDbType.NVarChar, 256).Value = person.Issuer;
                    command.Parameters.Add("@subject", SqlDbType.NVarChar, 128).Value = person.Subject;
                    return await run(command).ConfigureAwait(false);
                },
                RetryDelay,
                cancellationToken);
    }
}
