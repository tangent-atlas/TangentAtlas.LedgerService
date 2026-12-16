// <copyright file="EodhdDbContext.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Eodhd
{
    using System;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// The market archive (market-archive-design.md): EODHD's data in EODHD's shape, in the <c>eodhd</c> schema of the
    /// ledger's database, fetched once and added to day by day.  Every table is append-only: a row is added when the vendor's
    /// value differs from the last one kept, with when it was fetched, so the archive can be read as it stood at any time.
    /// A fresh start of the ledger (tools/Reset-Ledger.ps1) empties everything outside this schema and leaves it.  Its own
    /// context and migrations history, so it can move to its own database unchanged.  Public data licensed to Tangent Atlas,
    /// the same for every tenant: no <c>TenantId</c>.  Entity Framework creates and evolves the tables; the server reads and
    /// writes them with its own SQL.
    /// </summary>
    public sealed class EodhdDbContext : DbContext
    {
        /// <summary>The schema the tables are in.</summary>
        public const string Schema = "eodhd";

        /// <summary>
        /// Initializes a new instance of the <see cref="EodhdDbContext"/> class.
        /// </summary>
        /// <param name="options">The options.</param>
        public EodhdDbContext(DbContextOptions<EodhdDbContext> options)
            : base(options)
        {
        }

        /// <summary>Gets the daily bars.</summary>
        public DbSet<EodhdDailyBar> DailyBars => this.Set<EodhdDailyBar>();

        /// <summary>Gets the dividends.</summary>
        public DbSet<EodhdDividend> Dividends => this.Set<EodhdDividend>();

        /// <summary>Gets the splits.</summary>
        public DbSet<EodhdSplit> Splits => this.Set<EodhdSplit>();

        /// <summary>Gets the listings.</summary>
        public DbSet<EodhdListing> Listings => this.Set<EodhdListing>();

        /// <summary>Gets the fundamentals answers.</summary>
        public DbSet<EodhdFundamentals> Fundamentals => this.Set<EodhdFundamentals>();

        /// <summary>Gets the share counts.</summary>
        public DbSet<EodhdShareCount> ShareCounts => this.Set<EodhdShareCount>();

        /// <summary>Gets the rates.</summary>
        public DbSet<EodhdRate> Rates => this.Set<EodhdRate>();

        /// <summary>Gets what has been asked of each series.</summary>
        public DbSet<EodhdCoverage> Coverage => this.Set<EodhdCoverage>();

        /// <summary>Gets the requests made.</summary>
        public DbSet<EodhdFetch> Fetches => this.Set<EodhdFetch>();

        /// <inheritdoc/>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            modelBuilder.HasDefaultSchema(Schema);

            modelBuilder.Entity<EodhdDailyBar>(table =>
            {
                table.ToTable("DailyBar");
                table.HasKey(row => new { row.Code, row.Exchange, row.Date, row.FetchedAt });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Open).HasPrecision(19, 6);
                table.Property(row => row.High).HasPrecision(19, 6);
                table.Property(row => row.Low).HasPrecision(19, 6);
                table.Property(row => row.Close).HasPrecision(19, 6);
                table.Property(row => row.AdjustedClose).HasPrecision(19, 6);
            });

            modelBuilder.Entity<EodhdDividend>(table =>
            {
                table.ToTable("Dividend");
                table.HasKey(row => new { row.Code, row.Exchange, row.ExDate, row.FetchedAt });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Value).HasPrecision(19, 6);
                table.Property(row => row.UnadjustedValue).HasPrecision(19, 6);
                table.Property(row => row.Currency).HasMaxLength(8);
                table.Property(row => row.Period).HasMaxLength(32);
            });

            modelBuilder.Entity<EodhdSplit>(table =>
            {
                table.ToTable("Split");
                table.HasKey(row => new { row.Code, row.Exchange, row.Date, row.FetchedAt });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Ratio).HasMaxLength(48);
            });

            modelBuilder.Entity<EodhdListing>(table =>
            {
                table.ToTable("Listing");
                table.HasKey(row => new { row.Code, row.Exchange, row.FetchedAt });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Name).HasMaxLength(256);
                table.Property(row => row.Venue).HasMaxLength(32);
                table.Property(row => row.Country).HasMaxLength(64);
                table.Property(row => row.Currency).HasMaxLength(8);
                table.Property(row => row.Type).HasMaxLength(48);
                table.Property(row => row.Isin).HasMaxLength(16);
            });

            modelBuilder.Entity<EodhdFundamentals>(table =>
            {
                table.ToTable("Fundamentals");
                table.HasKey(row => new { row.Code, row.Exchange, row.FetchedAt });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Sections).HasMaxLength(128);
                table.Property(row => row.BodyHash).HasColumnType("binary(32)");
            });

            modelBuilder.Entity<EodhdShareCount>(table =>
            {
                table.ToTable("ShareCount");
                table.HasKey(row => new { row.Code, row.Exchange, row.PeriodEnd, row.Period, row.FetchedAt });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Shares).HasPrecision(24, 4);
            });

            modelBuilder.Entity<EodhdRate>(table =>
            {
                table.ToTable("Rate");
                table.HasKey(row => new { row.Code, row.Date, row.FetchedAt });
                table.Property(row => row.Code).HasMaxLength(32);
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Rate).HasPrecision(9, 6);
            });

            modelBuilder.Entity<EodhdCoverage>(table =>
            {
                table.ToTable("Coverage");
                table.HasKey(row => new { row.Series, row.Code, row.Exchange });
                Listing(table.Property(row => row.Code), table.Property(row => row.Exchange));
                table.Property(row => row.CheckedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.WholeAt).HasColumnType("datetime2(3)");
            });

            modelBuilder.Entity<EodhdFetch>(table =>
            {
                table.ToTable("Fetch");
                table.HasKey(row => new { row.Endpoint, row.Request, row.FetchedAt });
                table.Property(row => row.Endpoint).HasMaxLength(48);
                table.Property(row => row.Request).HasMaxLength(400);
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
                table.Property(row => row.Message).HasMaxLength(400);
            });
        }

        /// <summary>A listing's key columns: EODHD's code and exchange.</summary>
        private static void Listing(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<string> code, Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder<string> exchange)
        {
            code.HasMaxLength(32);
            exchange.HasMaxLength(16);
        }
    }
}
