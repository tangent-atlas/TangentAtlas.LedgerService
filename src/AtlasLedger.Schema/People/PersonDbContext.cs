// <copyright file="PersonDbContext.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.People
{
    using System;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// What people tell Tangent Atlas about themselves and nobody else sees, in the <c>person</c> schema: apart from the
    /// <c>community</c> schema, which holds only what they show others, and outside the tenants, because it is theirs and not a
    /// household's.
    /// </summary>
    public sealed class PersonDbContext : DbContext
    {
        /// <summary>The schema the tables are in.</summary>
        public const string Schema = "person";

        /// <summary>Compares text exactly: two sign-ins are never the same by case.</summary>
        private const string Exact = "Latin1_General_BIN2";

        /// <summary>
        /// Initializes a new instance of the <see cref="PersonDbContext"/> class.
        /// </summary>
        /// <param name="options">The options.</param>
        public PersonDbContext(DbContextOptions<PersonDbContext> options)
            : base(options)
        {
        }

        /// <summary>Gets the people's details.</summary>
        public DbSet<PersonDetailsRow> Details => this.Set<PersonDetailsRow>();

        /// <inheritdoc/>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            modelBuilder.HasDefaultSchema(Schema);
            modelBuilder.Entity<PersonDetailsRow>(table =>
            {
                table.ToTable("Details");
                table.HasKey(row => new { row.Issuer, row.Subject });
                table.Property(row => row.Issuer).HasMaxLength(256).UseCollation(Exact);
                table.Property(row => row.Subject).HasMaxLength(128).UseCollation(Exact);
            });
        }
    }
}
