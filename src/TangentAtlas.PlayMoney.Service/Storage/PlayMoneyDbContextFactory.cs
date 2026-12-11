// <copyright file="PlayMoneyDbContextFactory.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Storage
{
    using System;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.EntityFrameworkCore.Design;

    /// <summary>Makes the schema's context, for the migrations tool and for migrating at startup.</summary>
    public sealed class PlayMoneyDbContextFactory : IDesignTimeDbContextFactory<PlayMoneyDbContext>
    {
        /// <summary>The variable the migrations tool reads a connection string from.</summary>
        public const string ConnectionVariable = "PLAYMONEY_SCHEMA_CONNECTION";

        /// <summary>The development database: SQL Server's default instance on this PC.</summary>
        public const string DevelopmentConnection = "Server=.;Database=PlayMoney;Integrated Security=true;TrustServerCertificate=true";

        /// <summary>Makes a context for a database.</summary>
        /// <param name="connectionString">The database.</param>
        /// <returns>The context.</returns>
        public static PlayMoneyDbContext Create(string connectionString)
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
            var options = new DbContextOptionsBuilder<PlayMoneyDbContext>().UseSqlServer(connectionString).Options;
            return new PlayMoneyDbContext(options);
        }

        /// <inheritdoc/>
        public PlayMoneyDbContext CreateDbContext(string[] args) =>
            Create(Environment.GetEnvironmentVariable(ConnectionVariable) is { Length: > 0 } connection ? connection : DevelopmentConnection);
    }
}
