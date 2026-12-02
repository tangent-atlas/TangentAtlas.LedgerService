// <copyright file="MarketDbContextFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Design;

    /// <summary>
    /// Creates the market context for the Entity Framework tools (<c>dotnet ef ... --context MarketDbContext</c>), from the
    /// same connection as the ledger's schema.
    /// </summary>
    public sealed class MarketDbContextFactory : IDesignTimeDbContextFactory<MarketDbContext>
    {
        /// <summary>
        /// Creates a context for a database.
        /// </summary>
        /// <param name="connectionString">The database's connection string.</param>
        /// <returns>The context.</returns>
        public static MarketDbContext Create(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            var options = new DbContextOptionsBuilder<MarketDbContext>()
                .UseSqlServer(connectionString, sql => sql
                    .MigrationsAssembly(typeof(MarketDbContextFactory).Assembly.GetName().Name)
                    .MigrationsHistoryTable("__EFMigrationsHistory", MarketDbContext.Schema))
                .Options;
            return new MarketDbContext(options);
        }

        /// <inheritdoc/>
        public MarketDbContext CreateDbContext(string[] args) =>
            Create(Environment.GetEnvironmentVariable(LedgerDbContextFactory.ConnectionVariable) is { Length: > 0 } connection ? connection : LedgerDbContextFactory.DevelopmentConnection);
    }
}
