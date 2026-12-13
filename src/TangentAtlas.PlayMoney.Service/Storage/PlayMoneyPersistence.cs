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
    /// Brokerage until it is durable; saves run one at a time, in the order their changes were taken.  A save, and the startup's
    /// migration and load, are tried again <see cref="RetryAttempts"/> times, the wait doubling from <see cref="RetryDelay"/>, to
    /// ride out an Azure SQL failover or the database resuming from its pause (up to about a minute); a save that still fails
    /// stops the Brokerage (fail-stop).  A save is one database transaction, so trying it again writes it once.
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

        /// <summary>Gets how many times a failed save, or the startup's migration and load, is tried again (none by default).</summary>
        public int RetryAttempts { get; init; }

        /// <summary>Gets the wait before the first try again; each later wait is twice the one before.</summary>
        public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(200);

        /// <inheritdoc/>
        public async Task StartAsync(CancellationToken cancellationToken)
        {
            if (store is null)
            {
                return;
            }

            var snapshot = await this.RetryAsync(
                async () =>
                {
                    if (this.MigrateConnectionString is { } connection)
                    {
                        await using var context = PlayMoneyDbContextFactory.Create(connection);
                        await context.Database.MigrateAsync(cancellationToken);
                    }

                    return await store.LoadAsync(cancellationToken);
                },
                cancellationToken);
            book.Restore(snapshot);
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
                    await this.RetryAsync(
                        async () =>
                        {
                            await store.SaveAsync(changes, CancellationToken.None);
                            return true;
                        },
                        CancellationToken.None);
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

        [LoggerMessage(Level = LogLevel.Warning, Message = "The database didn't answer ({Reason}); trying again in {Delay} (attempt {Attempt} of {Attempts}).")]
        private static partial void LogRetry(ILogger logger, string reason, TimeSpan delay, int attempt, int attempts);

        private async Task<T> RetryAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
        {
            var delay = this.RetryDelay;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    return await action();
                }
                catch (Exception exception) when (attempt < this.RetryAttempts && exception is not OperationCanceledException)
                {
                    LogRetry(logger, exception.Message, delay, attempt + 1, this.RetryAttempts);
                }

                await Task.Delay(delay, cancellationToken);
                delay *= 2;
            }
        }
    }
}
