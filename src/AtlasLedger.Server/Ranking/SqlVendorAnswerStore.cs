// <copyright file="SqlVendorAnswerStore.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Data;
    using System.IO;
    using System.IO.Compression;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.SqlClient;

    /// <summary>
    /// The vendors' answers in the market database (<c>market.VendorAnswer</c>, created by the schema's migrations),
    /// gzip-compressed.  Each answer is a new row, never an update, so earlier answers stay.  Reads and writes wait out a
    /// waking serverless database, as the ranking store's do.
    /// </summary>
    public sealed class SqlVendorAnswerStore : IVendorAnswerStore
    {
        private readonly string connectionString;

        /// <summary>Initializes a new instance of the <see cref="SqlVendorAnswerStore"/> class.</summary>
        /// <param name="connectionString">The ledger database's connection string.</param>
        public SqlVendorAnswerStore(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            this.connectionString = connectionString;
        }

        /// <summary>Compresses a body for keeping.</summary>
        /// <param name="body">The body as it came.</param>
        /// <returns>It gzip-compressed.</returns>
        public static byte[] Compress(byte[] body)
        {
            ArgumentNullException.ThrowIfNull(body);
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                gzip.Write(body);
            }

            return output.ToArray();
        }

        /// <summary>Restores a kept body.</summary>
        /// <param name="kept">The body gzip-compressed.</param>
        /// <returns>The body as it came.</returns>
        public static byte[] Decompress(byte[] kept)
        {
            ArgumentNullException.ThrowIfNull(kept);
            using var input = new MemoryStream(kept);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            gzip.CopyTo(output);
            return output.ToArray();
        }

        /// <inheritdoc/>
        public Task<(DateTime FetchedAt, byte[] Body)?> LatestAsync(string source, string request, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = new SqlConnection(this.connectionString);
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand("SELECT TOP (1) FetchedAt, Body FROM market.VendorAnswer WHERE Source = @source AND Request = @request ORDER BY FetchedAt DESC;", connection);
                    command.Parameters.Add("@source", SqlDbType.NVarChar, 16).Value = source;
                    command.Parameters.Add("@request", SqlDbType.NVarChar, 400).Value = request;
                    await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                    return await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
                        ? ((DateTime FetchedAt, byte[] Body)?)(DateTime.SpecifyKind(reader.GetDateTime(0), DateTimeKind.Utc), Decompress((byte[])reader[1]))
                        : null;
                },
                SqlRankingStore.RetryDelay,
                cancellationToken);

        /// <inheritdoc/>
        public Task SaveAsync(string source, string request, DateTime fetchedAt, byte[] body, CancellationToken cancellationToken) =>
            SqlRankingStore.WithRetriesAsync(
                async () =>
                {
                    await using var connection = new SqlConnection(this.connectionString);
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    await using var command = new SqlCommand("INSERT INTO market.VendorAnswer (Source, Request, FetchedAt, Body) VALUES (@source, @request, @fetchedAt, @body);", connection);
                    command.Parameters.Add("@source", SqlDbType.NVarChar, 16).Value = source;
                    command.Parameters.Add("@request", SqlDbType.NVarChar, 400).Value = request;
                    command.Parameters.Add("@fetchedAt", SqlDbType.DateTime2, 3).Value = fetchedAt;
                    command.Parameters.Add("@body", SqlDbType.VarBinary, -1).Value = Compress(body);
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    return true;
                },
                SqlRankingStore.RetryDelay,
                cancellationToken);
    }
}
