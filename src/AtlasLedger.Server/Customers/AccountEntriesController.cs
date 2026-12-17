// <copyright file="AccountEntriesController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Customers
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Events;
    using AtlasLedger.Server.Market;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// Takes what a person enters by hand in a Play Money account (<see cref="AccountEntries"/>): 200 when committed (or
    /// already as asked), 404 for an account the tenant doesn't have, 409 when the request conflicts with what the log has,
    /// 422 listing every problem, 503 when the account's broker doesn't answer.  A brokerage account's entry goes to the Play
    /// Money Brokerage and comes back as its records (<see cref="BrokerEntries"/>).
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/accounts/{accountId:guid}")]
    public sealed class AccountEntriesController : ControllerBase
    {
        private readonly Ledger ledger;

        private readonly TimeProvider timeProvider;

        private readonly BrokerEntries entries;

        private readonly SecurityList list;

        /// <summary>
        /// Initializes a new instance of the <see cref="AccountEntriesController"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="timeProvider">The clock: when an entry was made is the server's to say.</param>
        /// <param name="entries">Sends a brokerage account's entries to its broker.</param>
        /// <param name="list">The server's US list: what the Play Money Brokerage offers.</param>
        public AccountEntriesController(Ledger ledger, TimeProvider timeProvider, BrokerEntries entries, SecurityList list)
        {
            this.ledger = ledger;
            this.timeProvider = timeProvider;
            this.entries = entries;
            this.list = list;
        }

        /// <summary>
        /// Opens a Play Money brokerage account at the Play Money Brokerage, with nothing in it: 200 with its number there
        /// (opening it again changes nothing), 404 for an account the tenant doesn't have, 422 for one that isn't held there,
        /// 503 when the Brokerage doesn't answer.  What the person puts in is then added as its cash (holdings).
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The account's number and name at the broker.</returns>
        [HttpPost("open")]
        [Authorize(Policy = LedgerAccessPolicies.AccountWrite)]
        public async Task<IActionResult> OpenAtBrokerAsync(Guid tenantId, Guid accountId, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is not { } partition || AccountEntries.OpenAtBroker(partition, accountId, this.entries.Has) is not { } decision)
            {
                return this.NotFound();
            }

            if (decision.Problem is { } problem)
            {
                return this.UnprocessableEntity(new { problems = new[] { problem } });
            }

            try
            {
                var account = await this.entries.OpenAsync(partition, accountId, decision.Number, decision.Name, cancellationToken).ConfigureAwait(false);
                return this.Ok(new { accountNumber = account.Id.Number, name = account.Name });
            }
            catch (TangentAtlas.Brokers.BrokerException exception) when (exception.Kind == TangentAtlas.Brokers.BrokerFailureKind.Refused)
            {
                return this.UnprocessableEntity(new { problems = new[] { exception.Message } });
            }
            catch (TangentAtlas.Brokers.BrokerException exception)
            {
                return this.StatusCode(StatusCodes.Status503ServiceUnavailable, new { problems = new[] { $"The broker didn't answer: {exception.Message} Send it again." } });
            }
        }

        /// <summary>Enters a new account's opening balance.</summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">The balance.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it, once it is durable.</returns>
        [HttpPost("opening-balance")]
        [Authorize(Policy = LedgerAccessPolicies.AccountWrite)]
        public Task<IActionResult> OpenAsync(Guid tenantId, Guid accountId, [FromBody] OpeningBalanceRequest request, CancellationToken cancellationToken) =>
            this.AnswerAsync(tenantId, accountId, request?.TransactionId ?? Guid.Empty, partition => AccountEntries.Open(partition, accountId, request!, this.timeProvider.GetUtcNow(), this.entries.Has), cancellationToken);

        /// <summary>Enters what an account should hold.</summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">What it should hold.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it, once it is durable.</returns>
        [HttpPost("holdings")]
        [Authorize(Policy = LedgerAccessPolicies.AccountWrite)]
        public Task<IActionResult> ChangeAsync(Guid tenantId, Guid accountId, [FromBody] HoldingsChangeRequest request, CancellationToken cancellationToken) =>
            this.AnswerAsync(tenantId, accountId, request?.TransactionId ?? Guid.Empty, partition => AccountEntries.Change(partition, accountId, request!, this.timeProvider.GetUtcNow(), this.entries.Has, this.list.Count == 0 ? null : this.list.Has), cancellationToken);

        private async Task<IActionResult> AnswerAsync(Guid tenantId, Guid accountId, Guid transactionId, Func<LedgerPartition, EntryDecision?> decide, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is not { } partition)
            {
                return this.NotFound();
            }

            TransactionOutcome? outcome;
            try
            {
                outcome = await this.entries.EnterAsync(partition, accountId, transactionId, () => decide(partition), cancellationToken).ConfigureAwait(false);
            }
            catch (TangentAtlas.Brokers.BrokerException exception)
            {
                // Nothing is lost: each transfer is keyed on the request, so sending it again moves it once.
                return this.StatusCode(StatusCodes.Status503ServiceUnavailable, new TransactionResult(transactionId, TransactionStatus.Refused, null, [$"The broker didn't answer: {exception.Message} Send it again."]));
            }

            if (outcome is null)
            {
                return this.NotFound();
            }

            if (outcome.Sequence is { } sequence)
            {
                await partition.WaitUntilDurableAsync(sequence, cancellationToken).ConfigureAwait(false);
            }

            return outcome.Result.Status switch
            {
                TransactionStatus.Refused when outcome.IsConflict => this.Conflict(outcome.Result),
                TransactionStatus.Refused => this.UnprocessableEntity(outcome.Result),
                _ => this.Ok(outcome.Result),
            };
        }
    }
}
