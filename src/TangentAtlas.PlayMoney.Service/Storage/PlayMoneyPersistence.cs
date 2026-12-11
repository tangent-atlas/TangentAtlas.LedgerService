// <copyright file="PlayMoneyPersistence.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Storage
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.EntityFrameworkCore;
    using Microsoft.Extensions.Hosting;
    using Microsoft.Extensions.Logging;
    using TangentAtlas.PlayMoney;
    using TangentAtlas.PlayMoney.Storage;

    /// <summary>
    /// Keeps the books durable.  At startup it migrates the database and loads the books before the service takes requests.  Each
    /// request that may have changed something awaits <see cref="FlushAsync"/> before it is answered, so nothing leaves the
    /// Brokerage until it is durable; saves run one at a time, in the order their changes were taken.  A failed save stops the
    /// Brokerage (fail-stop).
    /// </summary>
    /// <param name="book">The books.</param>
    /// <param name="store">The database, or null to keep the books in memory only.</param>
    /// <param name="lifetime">The host, stopped on a failed save.</param>
    /// <param name="logger">The log.</param>
    public sealed partial class PlayMoneyPersistence(PlayMoneyBook book, IPlayMoneyStore? store, IHostApplicationLifetime lifetime, ILogger<PlayMoneyPersistence> logger) : IHostedService, IDisposable
    {
        private readonly SemaphoreSlim saving = new(1, 1);
        private bool failed;

        /// <summary>Gets the connection string to migrate before loading, if the store is the SQL database.</summary>
        public string? MigrateConnectionString { get; init; }

        /// <inheritdoc/>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            if (store is null)
            {
                return;
            }

            if (this.MigrateConnectionString is { } connection)
            {
                await using var context = PlayMoneyDbContextFactory.Create(connection);
                await context.Database.MigrateAsync(cancellationToken);
            }

            book.Restore(await store.LoadAsync(cancellationToken));
            _ = book.TakeChanges();
        }

        /// <inheritdoc/>
        public Task StopAsync(CancellationToken cancellationToken) => this.FlushAsync(cancellationToken);

        /// <summary>Saves everything changed so far.</summary>
        /// <param name="cancellationToken">Cancels waiting for the save (not the save).</param>
        /// <returns>A task that completes when the changes are durable.</returns>
        public async Task FlushAsync(CancellationToken cancellationToken)
        {
            if (store is null)
            {
                _ = book.TakeChanges();
                return;
            }

            await this.saving.WaitAsync(cancellationToken);
            try
            {
                if (this.failed)
                {
                    throw new InvalidOperationException("The Brokerage is stopping: a save failed.");
                }

                var changes = book.TakeChanges();
                if (changes.IsEmpty)
                {
                    return;
                }

                try
                {
                    await store.SaveAsync(changes, CancellationToken.None);
                }
                catch (Exception exception)
                {
                    this.failed = true;
                    LogSaveFailed(logger, exception);
                    lifetime.StopApplication();
                    throw;
                }
            }
            finally
            {
                this.saving.Release();
            }
        }

        /// <inheritdoc/>
        public void Dispose() => this.saving.Dispose();

        [LoggerMessage(Level = LogLevel.Critical, Message = "A save failed; the Brokerage is stopping.")]
        private static partial void LogSaveFailed(ILogger logger, Exception exception);
    }
}
