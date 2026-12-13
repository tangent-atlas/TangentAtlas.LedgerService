// <copyright file="PlayMoneyPersistenceTests.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers.Tests
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging.Abstractions;
    using TangentAtlas.PlayMoney.Service.Storage;
    using TangentAtlas.PlayMoney.Storage;
    using Xunit;

    /// <summary>The Brokerage rides out a database that is briefly away, and stops when it stays away.</summary>
    public sealed class PlayMoneyPersistenceTests
    {
        private static CancellationToken Token => TestContext.Current.CancellationToken;

        [Fact]
        public async Task ASaveThatFailsWhileTheDatabaseResumesIsTriedAgainAndKept()
        {
            var fixture = new PlayMoneyFixture();
            var store = new FlakyStore(failures: 2);
            var lifetime = new Lifetime();
            var persistence = new PlayMoneyPersistence(fixture.Book, store, lifetime, NullLogger<PlayMoneyPersistence>.Instance)
            {
                RetryAttempts = 3,
                RetryDelay = TimeSpan.FromMilliseconds(1),
            };

            await persistence.FlushAsync(Token);

            Assert.Equal((3, 1, false), (store.Attempts, store.Saved, lifetime.Stopped));
        }

        [Fact]
        public async Task ASaveThatStillFailsAfterEveryTryStopsTheBrokerage()
        {
            var fixture = new PlayMoneyFixture();
            var store = new FlakyStore(failures: 10);
            var lifetime = new Lifetime();
            var persistence = new PlayMoneyPersistence(fixture.Book, store, lifetime, NullLogger<PlayMoneyPersistence>.Instance)
            {
                RetryAttempts = 2,
                RetryDelay = TimeSpan.FromMilliseconds(1),
            };

            await Assert.ThrowsAsync<InvalidOperationException>(() => persistence.FlushAsync(Token));

            Assert.Equal((3, 0, true), (store.Attempts, store.Saved, lifetime.Stopped));
        }

        private sealed class FlakyStore(int failures) : IPlayMoneyStore
        {
            public int Attempts { get; private set; }

            public int Saved { get; private set; }

            public Task<PlayMoneySnapshot> LoadAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

            public Task SaveAsync(PlayMoneySnapshot changes, CancellationToken cancellationToken)
            {
                this.Attempts++;
                if (this.Attempts <= failures)
                {
                    throw new InvalidOperationException("The database is resuming.");
                }

                this.Saved++;
                return Task.CompletedTask;
            }
        }

        private sealed class Lifetime : IHostApplicationLifetime
        {
            public bool Stopped { get; private set; }

            public CancellationToken ApplicationStarted => CancellationToken.None;

            public CancellationToken ApplicationStopping => CancellationToken.None;

            public CancellationToken ApplicationStopped => CancellationToken.None;

            public void StopApplication() => this.Stopped = true;
        }
    }
}
