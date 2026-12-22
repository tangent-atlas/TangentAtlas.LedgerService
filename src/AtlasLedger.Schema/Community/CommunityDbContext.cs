// <copyright file="CommunityDbContext.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Schema.Community
{
    using System;
    using Microsoft.EntityFrameworkCore;

    /// <summary>
    /// What people choose to show one another, in the <c>community</c> schema: a public name and picture, and the one portfolio
    /// each has published.  It belongs to people and not to households, so it is outside the ledger's model and its tenants,
    /// as the <c>market</c> schema is.  Entity Framework creates and evolves the tables; the server reads and writes them with
    /// its own SQL.
    /// </summary>
    public sealed class CommunityDbContext : DbContext
    {
        /// <summary>The schema the tables are in.</summary>
        public const string Schema = "community";

        /// <summary>Compares text exactly: two sign-ins, or two names already reduced to a key, are never the same by case.</summary>
        private const string Exact = "Latin1_General_BIN2";

        /// <summary>
        /// Initializes a new instance of the <see cref="CommunityDbContext"/> class.
        /// </summary>
        /// <param name="options">The options.</param>
        public CommunityDbContext(DbContextOptions<CommunityDbContext> options)
            : base(options)
        {
        }

        /// <summary>Gets the profiles.</summary>
        public DbSet<CommunityProfile> Profiles => this.Set<CommunityProfile>();

        /// <summary>Gets which sign-in owns which profile.</summary>
        public DbSet<CommunityProfileIdentity> ProfileIdentities => this.Set<CommunityProfileIdentity>();

        /// <summary>Gets the display names taken.</summary>
        public DbSet<CommunityNameClaim> NameClaims => this.Set<CommunityNameClaim>();

        /// <summary>Gets the pictures.</summary>
        public DbSet<CommunityAvatar> Avatars => this.Set<CommunityAvatar>();

        /// <summary>Gets the published portfolios.</summary>
        public DbSet<CommunityEntry> Entries => this.Set<CommunityEntry>();

        /// <summary>Gets the published portfolios' daily returns.</summary>
        public DbSet<CommunityEntryDay> EntryDays => this.Set<CommunityEntryDay>();

        /// <summary>Gets the leaderboards, one a day.</summary>
        public DbSet<CommunityBoard> Boards => this.Set<CommunityBoard>();

        /// <summary>Gets the figures on them.</summary>
        public DbSet<CommunityStanding> Standings => this.Set<CommunityStanding>();

        /// <summary>Gets what was agreed to.</summary>
        public DbSet<CommunityConsentLog> ConsentLogs => this.Set<CommunityConsentLog>();

        /// <inheritdoc/>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            modelBuilder.HasDefaultSchema(Schema);

            modelBuilder.Entity<CommunityProfile>(table =>
            {
                table.ToTable("Profile");
                table.HasKey(row => row.ProfileId);
                table.Property(row => row.ProfileId).ValueGeneratedNever();
                table.Property(row => row.DisplayName).HasMaxLength(24);
            });

            modelBuilder.Entity<CommunityProfileIdentity>(table =>
            {
                table.ToTable("ProfileIdentity");
                table.HasKey(row => new { row.Issuer, row.Subject });
                table.Property(row => row.Issuer).HasMaxLength(256).UseCollation(Exact);
                table.Property(row => row.Subject).HasMaxLength(128).UseCollation(Exact);
            });

            modelBuilder.Entity<CommunityNameClaim>(table =>
            {
                table.ToTable("NameClaim");
                table.HasKey(row => row.NameKey);
                table.Property(row => row.NameKey).HasMaxLength(48).UseCollation(Exact);
            });

            modelBuilder.Entity<CommunityAvatar>(table =>
            {
                table.ToTable("Avatar");
                table.HasKey(row => row.AvatarId);
                table.Property(row => row.AvatarId).ValueGeneratedNever();
            });

            modelBuilder.Entity<CommunityEntry>(table =>
            {
                table.ToTable("Entry");
                table.HasKey(row => row.ProfileId);
                table.Property(row => row.ProfileId).ValueGeneratedNever();
                table.Property(row => row.PublicName).HasMaxLength(32);
            });

            modelBuilder.Entity<CommunityEntryDay>(table =>
            {
                table.ToTable("EntryDay");
                table.HasKey(row => new { row.ProfileId, row.Date });
                table.Property(row => row.Return).HasPrecision(18, 10);
                table.Property(row => row.RiskFreeReturn).HasPrecision(18, 10);
            });

            modelBuilder.Entity<CommunityBoard>(table =>
            {
                table.ToTable("Board");
                table.HasKey(row => row.BoardDate);
            });

            modelBuilder.Entity<CommunityStanding>(table =>
            {
                table.ToTable("Standing");
                table.HasKey(row => new { row.BoardDate, row.ProfileId });
                table.Property(row => row.SharpeRatio).HasPrecision(28, 6);
                table.Property(row => row.TotalReturn).HasPrecision(28, 6);
                table.Property(row => row.Volatility).HasPrecision(28, 6);
                table.Property(row => row.MaximumDrawdown).HasPrecision(28, 6);
            });

            modelBuilder.Entity<CommunityConsentLog>(table =>
            {
                table.ToTable("ConsentLog");
                table.HasKey(row => row.ConsentLogId);
                table.Property(row => row.ConsentLogId).ValueGeneratedNever();
                table.Property(row => row.Action).HasMaxLength(16);
                table.Property(row => row.PublicName).HasMaxLength(32);
                table.Property(row => row.Wording).HasMaxLength(32);
            });
        }
    }
}
