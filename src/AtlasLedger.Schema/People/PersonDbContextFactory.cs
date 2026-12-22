// <copyright file="PersonDbContextFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.People
{
    using System;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Design;

    /// <summary>
    /// Creates the person context for the Entity Framework tools (<c>dotnet ef ... --context PersonDbContext</c>), from the
    /// same connection as the ledger's schema.
    /// </summary>
    public sealed class PersonDbContextFactory : IDesignTimeDbContextFactory<PersonDbContext>
    {
        /// <summary>
        /// Creates a context for a database.
        /// </summary>
        /// <param name="connectionString">The database's connection string.</param>
        /// <returns>The context.</returns>
        public static PersonDbContext Create(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            var options = new DbContextOptionsBuilder<PersonDbContext>()
                .UseSqlServer(connectionString, sql => sql
                    .MigrationsAssembly(typeof(PersonDbContextFactory).Assembly.GetName().Name)
                    .MigrationsHistoryTable("__EFMigrationsHistory", PersonDbContext.Schema))
                .Options;
            return new PersonDbContext(options);
        }

        /// <inheritdoc/>
        public PersonDbContext CreateDbContext(string[] args) =>
            Create(Environment.GetEnvironmentVariable(LedgerDbContextFactory.ConnectionVariable) is { Length: > 0 } connection ? connection : LedgerDbContextFactory.DevelopmentConnection);
    }
}
