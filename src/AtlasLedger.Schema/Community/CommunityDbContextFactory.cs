// <copyright file="CommunityDbContextFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Design;

    /// <summary>
    /// Creates the community context for the Entity Framework tools (<c>dotnet ef ... --context CommunityDbContext</c>), from the
    /// same connection as the ledger's schema.
    /// </summary>
    public sealed class CommunityDbContextFactory : IDesignTimeDbContextFactory<CommunityDbContext>
    {
        /// <summary>
        /// Creates a context for a database.
        /// </summary>
        /// <param name="connectionString">The database's connection string.</param>
        /// <returns>The context.</returns>
        public static CommunityDbContext Create(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            var options = new DbContextOptionsBuilder<CommunityDbContext>()
                .UseSqlServer(connectionString, sql => sql
                    .MigrationsAssembly(typeof(CommunityDbContextFactory).Assembly.GetName().Name)
                    .MigrationsHistoryTable("__EFMigrationsHistory", CommunityDbContext.Schema))
                .Options;
            return new CommunityDbContext(options);
        }

        /// <inheritdoc/>
        public CommunityDbContext CreateDbContext(string[] args) =>
            Create(Environment.GetEnvironmentVariable(LedgerDbContextFactory.ConnectionVariable) is { Length: > 0 } connection ? connection : LedgerDbContextFactory.DevelopmentConnection);
    }
}
