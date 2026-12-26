// <copyright file="PlayMoneyDbContext.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Storage
{
    using System;
    using Microsoft.EntityFrameworkCore;
    using TangentAtlas.PlayMoney.Storage;

    /// <summary>
    /// The Brokerage's database schema, for its migrations only: the Brokerage reads and writes with its own SQL
    /// (<see cref="SqlPlayMoneyStore"/>).  Primary keys only, enums as numbers, as in the ledger's database.
    /// </summary>
    /// <param name="options">The context's options.</param>
    public sealed class PlayMoneyDbContext(DbContextOptions<PlayMoneyDbContext> options) : DbContext(options)
    {
        /// <summary>The length of an ID, a symbol or a key.</summary>
        public const int KeyLength = 64;

        /// <summary>The length of a name, a reason or a description.</summary>
        public const int TextLength = 400;

        /// <inheritdoc/>
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            ArgumentNullException.ThrowIfNull(modelBuilder);
            modelBuilder.Entity<SecurityRow>(e =>
            {
                e.ToTable("Security");
                e.HasKey(r => r.SecurityId);
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
                e.Property(r => r.Symbol).HasMaxLength(KeyLength);
                e.Property(r => r.Name).HasMaxLength(TextLength);
                e.Property(r => r.Exchange).HasMaxLength(KeyLength);
                e.Property(r => r.Currency).HasMaxLength(8);
            });
            modelBuilder.Entity<PriceRow>(e =>
            {
                e.ToTable("Price");
                e.HasKey(r => r.SecurityId);
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
                e.Property(r => r.Last).HasPrecision(28, 10);
                e.Property(r => r.Close).HasPrecision(28, 10);
            });
            modelBuilder.Entity<CustomerRow>(e =>
            {
                e.ToTable("Customer");
                e.HasKey(r => r.CustomerId);
                e.Property(r => r.CustomerId).HasMaxLength(KeyLength);
                e.Property(r => r.CustomerKey).HasMaxLength(TextLength);
                e.Property(r => r.TokenHash).HasMaxLength(KeyLength);
            });
            modelBuilder.Entity<AccountRow>(e =>
            {
                e.ToTable("Account");
                e.HasKey(r => r.AccountNumber);
                e.Property(r => r.AccountNumber).HasMaxLength(KeyLength);
                e.Property(r => r.Name).HasMaxLength(TextLength);
                e.Property(r => r.CustomerId).HasMaxLength(KeyLength);
                e.Property(r => r.Cash).HasPrecision(28, 10);
                e.Property(r => r.MarginLimit).HasPrecision(28, 10);
            });
            modelBuilder.Entity<PositionRow>(e =>
            {
                e.ToTable("Position");
                e.HasKey(r => new { r.AccountNumber, r.SecurityId });
                e.Property(r => r.AccountNumber).HasMaxLength(KeyLength);
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
                e.Property(r => r.Quantity).HasPrecision(28, 10);
            });
            modelBuilder.Entity<OrderRow>(e =>
            {
                e.ToTable("Order");
                e.HasKey(r => r.OrderId);
                e.Property(r => r.OrderId).HasMaxLength(KeyLength);
                e.Property(r => r.AccountNumber).HasMaxLength(KeyLength);
                e.Property(r => r.ClientOrderId).HasMaxLength(KeyLength);
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
                e.Property(r => r.Quantity).HasPrecision(28, 10);
                e.Property(r => r.Reason).HasMaxLength(TextLength);
            });
            modelBuilder.Entity<ExecutionRow>(e =>
            {
                e.ToTable("Execution");
                e.HasKey(r => r.ExecutionId);
                e.Property(r => r.ExecutionId).HasMaxLength(KeyLength);
                e.Property(r => r.OrderId).HasMaxLength(KeyLength);
                e.Property(r => r.Quantity).HasPrecision(28, 10);
                e.Property(r => r.Price).HasPrecision(28, 10);
            });
            modelBuilder.Entity<TransactionRow>(e =>
            {
                e.ToTable("Transaction");
                e.HasKey(r => r.TransactionId);
                e.Property(r => r.TransactionId).HasMaxLength(KeyLength);
                e.Property(r => r.AccountNumber).HasMaxLength(KeyLength);
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
                e.Property(r => r.Quantity).HasPrecision(28, 10);
                e.Property(r => r.Amount).HasPrecision(28, 10);
                e.Property(r => r.Fees).HasPrecision(28, 10);
                e.Property(r => r.OrderId).HasMaxLength(KeyLength);
                e.Property(r => r.Description).HasMaxLength(TextLength);
                e.Property(r => r.RequestKey).HasMaxLength(PlayMoneyBook.MaximumRequestKeyLength);
            });
            modelBuilder.Entity<CounterRow>(e =>
            {
                e.ToTable("Counter");
                e.HasKey(r => r.Name);
                e.Property(r => r.Name).HasMaxLength(KeyLength);
            });
            modelBuilder.Entity<CorporateActionRow>(e =>
            {
                e.ToTable("CorporateAction");
                e.HasKey(r => new { r.SecurityId, r.Day, r.Kind });
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
            });
            modelBuilder.Entity<DailyCloseRow>(e =>
            {
                e.ToTable("DailyClose");
                e.HasKey(r => new { r.SecurityId, r.Day });
                e.Property(r => r.SecurityId).HasMaxLength(KeyLength);
                e.Property(r => r.Close).HasPrecision(28, 10);
            });
        }
    }
}
