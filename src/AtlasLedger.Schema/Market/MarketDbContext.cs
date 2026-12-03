// <copyright file="MarketDbContext.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Market
{
    using System;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// The market history kept in our own database, in the <c>market</c> schema: the vendor's daily closes, cash dividends
    /// and splits by ticker, and the risk-free rate, as fetched; and the rankings built from them.  Public data licensed to Tangent Atlas, the same for every
    /// tenant, so these tables have no <c>TenantId</c>.  Only daily and historical values are kept; live prices and anything
    /// derived from them never are.  Entity Framework creates and evolves the tables; the server reads and writes them with its
    /// own SQL.
    /// </summary>
    public sealed class MarketDbContext : DbContext
    {
        /// <summary>The schema the tables are in.</summary>
        public const string Schema = "market";

        /// <summary>
        /// Initializes a new instance of the <see cref="MarketDbContext"/> class.
        /// </summary>
        /// <param name="options">The options.</param>
        public MarketDbContext(DbContextOptions<MarketDbContext> options)
            : base(options)
        {
        }

        /// <summary>Gets the closes.</summary>
        public DbSet<MarketClose> Closes => this.Set<MarketClose>();

        /// <summary>Gets the dividends.</summary>
        public DbSet<MarketDividend> Dividends => this.Set<MarketDividend>();

        /// <summary>Gets the splits.</summary>
        public DbSet<MarketSplit> Splits => this.Set<MarketSplit>();

        /// <summary>Gets the rates.</summary>
        public DbSet<MarketRate> Rates => this.Set<MarketRate>();

        /// <summary>Gets what has been fetched of each series.</summary>
        public DbSet<MarketSeries> Series => this.Set<MarketSeries>();

        /// <summary>Gets the rankings.</summary>
        public DbSet<MarketRanking> Rankings => this.Set<MarketRanking>();

        /// <summary>Gets the vendors' answers as they came.</summary>
        public DbSet<MarketVendorAnswer> VendorAnswers => this.Set<MarketVendorAnswer>();

        /// <inheritdoc/>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            modelBuilder.HasDefaultSchema(Schema);

            modelBuilder.Entity<MarketClose>(table =>
            {
                table.ToTable("Close");
                table.HasKey(row => new { row.Ticker, row.Date });
                table.Property(row => row.Ticker).HasMaxLength(32);
                table.Property(row => row.Close).HasPrecision(18, 6);
            });

            modelBuilder.Entity<MarketDividend>(table =>
            {
                table.ToTable("Dividend");
                table.HasKey(row => new { row.Ticker, row.ExDate });
                table.Property(row => row.Ticker).HasMaxLength(32);
                table.Property(row => row.Currency).HasMaxLength(3);
                table.Property(row => row.Amount).HasPrecision(18, 6);
            });

            modelBuilder.Entity<MarketSplit>(table =>
            {
                table.ToTable("Split");
                table.HasKey(row => new { row.Ticker, row.Date });
                table.Property(row => row.Ticker).HasMaxLength(32);
                table.Property(row => row.Ratio).HasPrecision(18, 6);
            });

            modelBuilder.Entity<MarketRate>(table =>
            {
                table.ToTable("Rate");
                table.HasKey(row => new { row.Code, row.Date });
                table.Property(row => row.Code).HasMaxLength(32);
                table.Property(row => row.Rate).HasPrecision(9, 6);
            });

            modelBuilder.Entity<MarketSeries>(table =>
            {
                table.ToTable("Series");
                table.HasKey(row => new { row.Kind, row.Code });
                table.Property(row => row.Code).HasMaxLength(32);
            });

            modelBuilder.Entity<MarketRanking>(table =>
            {
                table.ToTable("Ranking");
                table.HasKey(row => new { row.IndexCode, row.RankingDay, row.Rank });
                table.Property(row => row.IndexCode).HasMaxLength(16);
                table.Property(row => row.Code).HasMaxLength(32);
                table.Property(row => row.Cik).HasMaxLength(16);
                table.Property(row => row.Name).HasMaxLength(200);
                table.Property(row => row.Exchange).HasMaxLength(16);
                table.Property(row => row.MarketValue).HasPrecision(24, 2);
            });

            modelBuilder.Entity<MarketVendorAnswer>(table =>
            {
                table.ToTable("VendorAnswer");
                table.HasKey(row => new { row.Source, row.Request, row.FetchedAt });
                table.Property(row => row.Source).HasMaxLength(16);
                table.Property(row => row.Request).HasMaxLength(400);
                table.Property(row => row.FetchedAt).HasColumnType("datetime2(3)");
            });
        }
    }
}
