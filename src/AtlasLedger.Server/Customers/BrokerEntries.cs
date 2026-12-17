// <copyright file="BrokerEntries.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Customers
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Brokers;
    using AtlasLedger.Server.Events;
    using TangentAtlas.Brokers;

    /// <summary>
    /// Sends what a person enters in a Play Money brokerage account to the Play Money Brokerage, and brings it back: opening
    /// the account there, depositing its opening balance, moving shares and cash in and out.  The log gets the broker's
    /// records, as for any other account, carrying the person's request; the ledger writes nothing of its own.
    /// </summary>
    /// <param name="connections">The brokers.</param>
    /// <param name="importer">Brings the broker's records in.</param>
    public sealed class BrokerEntries(BrokerConnections connections, ActivityImporter importer)
    {
        /// <summary>Whether the ledger reaches a broker.</summary>
        /// <param name="source">The broker.</param>
        /// <returns>Whether it does.</returns>
        public bool Has(EventSource source) => connections.Find(source) is not null;

        /// <summary>
        /// Opens a Play Money brokerage account at its broker, with nothing in it, in the household's turn; opening it again
        /// changes nothing.
        /// </summary>
        /// <param name="partition">The household.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="number">Its number at the broker.</param>
        /// <param name="name">Its name there.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The account as the broker has it.</returns>
        public Task<BrokerAccount> OpenAsync(LedgerPartition partition, Guid accountId, string number, string name, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(partition);
            EventSource source;
            lock (partition.SyncRoot)
            {
                source = partition.FindAccount(accountId)!.Institution!.Source;
            }

            var route = connections.Find(source)!;
            return importer.InTurnAsync(
                partition.TenantId,
                async token =>
                {
                    // Signed out (the broker restarted, or another sign-in replaced this one): sign in again, once.
                    for (var attempt = 1; ; attempt++)
                    {
                        var (broker, connection) = await connections.ConnectAsync(route, partition.TenantId, token).ConfigureAwait(false);
                        try
                        {
                            if (broker is not IPlayMoneyAccounts accounts)
                            {
                                throw new BrokerException(new BrokerFailure(BrokerFailureKind.Refused, "This broker's accounts are its customers' own: they aren't opened from here."));
                            }

                            return await accounts.OpenAccountAsync(connection, new BrokerAccountId(number), name, token).ConfigureAwait(false);
                        }
                        catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.NeedsSignIn && attempt == 1)
                        {
                            connections.Forget(route.Source, partition.TenantId, connection);
                        }
                    }
                },
                cancellationToken);
        }

        /// <summary>Runs an entry in the household's turn, so no import or other entry runs alongside it.</summary>
        /// <param name="partition">The household.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="transactionId">The person's request.</param>
        /// <param name="decide">Decides what becomes of the entry, from the log as it stands.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it; null when the household has no such account.</returns>
        public Task<TransactionOutcome?> EnterAsync(LedgerPartition partition, Guid accountId, Guid transactionId, Func<EntryDecision?> decide, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(partition);
            ArgumentNullException.ThrowIfNull(decide);
            return importer.InTurnAsync<TransactionOutcome?>(
                partition.TenantId,
                async token => decide() is not { } decision ? null : decision.Outcome ?? await this.SendAsync(partition, accountId, transactionId, decision, token).ConfigureAwait(false),
                cancellationToken);
        }

        private async Task<TransactionOutcome> SendAsync(LedgerPartition partition, Guid accountId, Guid transactionId, EntryDecision decision, CancellationToken cancellationToken)
        {
            EventSource source;
            lock (partition.SyncRoot)
            {
                source = partition.FindAccount(accountId)!.Institution!.Source;
            }

            var route = connections.Find(source)!;
            try
            {
                var requests = await this.MoveAsync(route, partition.TenantId, decision, transactionId, cancellationToken).ConfigureAwait(false);
                var sequence = await importer.ImportAsync(partition, accountId, requests, cancellationToken).ConfigureAwait(false);
                return new TransactionOutcome(new TransactionResult(transactionId, sequence is null ? TransactionStatus.AlreadyCommitted : TransactionStatus.Committed, sequence, []));
            }
            catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.Refused)
            {
                return new TransactionOutcome(new TransactionResult(transactionId, TransactionStatus.Refused, null, [exception.Message]));
            }
        }

        private async Task<Dictionary<string, Guid>> MoveAsync(IBrokerRoute route, Guid tenantId, EntryDecision decision, Guid transactionId, CancellationToken cancellationToken)
        {
            // Signed out (the broker restarted, or another sign-in replaced this one): sign in again, once.
            for (var attempt = 1; ; attempt++)
            {
                var (broker, connection) = await connections.ConnectAsync(route, tenantId, cancellationToken).ConfigureAwait(false);
                try
                {
                    if (broker is not IPlayMoneyAccounts accounts)
                    {
                        throw new BrokerException(new BrokerFailure(BrokerFailureKind.Refused, "This broker's accounts are its customers' own: nothing is entered there by hand."));
                    }

                    var account = new BrokerAccountId(decision.AccountNumber!);
                    await accounts.OpenAccountAsync(connection, account, decision.AccountName ?? decision.AccountNumber!, cancellationToken).ConfigureAwait(false);
                    var requests = new Dictionary<string, Guid>(StringComparer.Ordinal);
                    foreach (var move in decision.Moves)
                    {
                        var made = move.SecurityId is { } securityId
                            ? await accounts.MoveSharesAsync(connection, account, move.RequestKey, securityId, move.Quantity, cancellationToken).ConfigureAwait(false)
                            : await accounts.MoveCashAsync(connection, account, move.RequestKey, move.Quantity, cancellationToken).ConfigureAwait(false);
                        requests[made.TransactionId] = transactionId;
                    }

                    return requests;
                }
                catch (BrokerException exception) when (exception.Kind == BrokerFailureKind.NeedsSignIn && attempt == 1)
                {
                    connections.Forget(route.Source, tenantId, connection);
                }
            }
        }
    }
}
