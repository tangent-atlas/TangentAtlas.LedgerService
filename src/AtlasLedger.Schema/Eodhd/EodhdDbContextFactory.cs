// <copyright file="EodhdDbContextFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Design;

    /// <summary>
    /// Creates the archive's context for the Entity Framework tools (<c>dotnet ef ... --context EodhdDbContext</c>), from
    /// the same connection as the ledger's schema; its migrations history is its own (<c>eodhd.__EFMigrationsHistory</c>).
    /// </summary>
    public sealed class EodhdDbContextFactory : IDesignTimeDbContextFactory<EodhdDbContext>
    {
        /// <summary>
        /// Creates a context for a database.
        /// </summary>
        /// <param name="connectionString">The database's connection string.</param>
        /// <returns>The context.</returns>
        public static EodhdDbContext Create(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            var options = new DbContextOptionsBuilder<EodhdDbContext>()
                .UseSqlServer(connectionString, sql => sql
                    .MigrationsAssembly(typeof(EodhdDbContextFactory).Assembly.GetName().Name)
                    .MigrationsHistoryTable("__EFMigrationsHistory", EodhdDbContext.Schema))
                .Options;
            return new EodhdDbContext(options);
        }

        /// <inheritdoc/>
        public EodhdDbContext CreateDbContext(string[] args) =>
            Create(Environment.GetEnvironmentVariable(LedgerDbContextFactory.ConnectionVariable) is { Length: > 0 } connection ? connection : LedgerDbContextFactory.DevelopmentConnection);
    }
}
