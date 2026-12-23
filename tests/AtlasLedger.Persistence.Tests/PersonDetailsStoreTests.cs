// <copyright file="PersonDetailsStoreTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Persistence.Tests
{
    extern alias server;

    using System;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Threading.Tasks;
    using AtlasLedger.Schema.People;
    using Microsoft.AspNetCore.DataProtection;
    using Microsoft.EntityFrameworkCore;
    using server::AtlasLedger.Server.Community;
    using server::AtlasLedger.Server.People;
    using Xunit;

    /// <summary>People's details, the same in memory and in SQL Server: each change is made from the one before it, and only once.</summary>
    public sealed class PersonDetailsStoreTests
    {
        private static readonly PersonIdentity Ann = new("https://issuer", "ann");

        private static readonly PersonIdentity Capitals = new("https://issuer", "ANN");

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task AChangeIsMadeFromTheOneBeforeIt(bool inMemory)
        {
            var token = TestContext.Current.CancellationToken;
            await using var database = inMemory ? null : await TestDatabase.CreateAsync(migrate: false, token);
            if (database != null)
            {
                await using var context = PersonDbContextFactory.Create(database.ConnectionString);
                await context.Database.MigrateAsync(token);
            }

            IPersonDetailsStore store = database == null ? new InMemoryPersonDetailsStore() : new SqlPersonDetailsStore(database.ConnectionString);
            Assert.Null(await store.FindAsync(Ann, token));
            Assert.False(await store.SaveAsync(Ann, 1, [1], DateTimeOffset.UtcNow, token));
            var first = await Task.WhenAll(Enumerable.Range(0, 8).Select(index => store.SaveAsync(Ann, 0, [(byte)index], DateTimeOffset.UtcNow, token)));
            Assert.Single(first, isKept => isKept);
            Assert.True(await store.SaveAsync(Ann, 1, [9, 9], DateTimeOffset.UtcNow, token));
            Assert.False(await store.SaveAsync(Ann, 1, [8], DateTimeOffset.UtcNow, token));
            var row = (await store.FindAsync(Ann, token))!.Value;
            Assert.Equal(2, row.Version);
            Assert.Equal([9, 9], row.Encrypted);
            Assert.Null(await store.FindAsync(Capitals, token));

            // One person's row can't be read as another's.
            var service = new PersonDetailsService(store, new EphemeralDataProtectionProvider(), TimeProvider.System);
            Assert.NotNull(await service.SaveAsync(Capitals, new PersonDetails { FirstName = "Ann" }, token));
            Assert.Equal("Ann", (await service.ReadAsync(Capitals, token)).FirstName);
            Assert.True(await store.SaveAsync(Ann, 2, (await store.FindAsync(Capitals, token))!.Value.Encrypted, DateTimeOffset.UtcNow, token));
            await Assert.ThrowsAnyAsync<CryptographicException>(() => service.ReadAsync(Ann, token));
        }
    }
}
