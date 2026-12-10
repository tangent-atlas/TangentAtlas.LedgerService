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
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// Takes what a person enters by hand in a Play Money account (<see cref="AccountEntries"/>): 200 when committed (or
    /// already as asked), 404 for an account the tenant doesn't have, 409 when the request conflicts with what the log has,
    /// 422 listing every problem.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/accounts/{accountId:guid}")]
    public sealed class AccountEntriesController : ControllerBase
    {
        private readonly Ledger ledger;

        private readonly TimeProvider timeProvider;

        /// <summary>
        /// Initializes a new instance of the <see cref="AccountEntriesController"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="timeProvider">The clock: when an entry was made is the server's to say.</param>
        public AccountEntriesController(Ledger ledger, TimeProvider timeProvider)
        {
            this.ledger = ledger;
            this.timeProvider = timeProvider;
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
            this.AnswerAsync(tenantId, partition => AccountEntries.Open(partition, accountId, request, this.timeProvider.GetUtcNow()), cancellationToken);

        /// <summary>Enters what an account should hold.</summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="accountId">The account.</param>
        /// <param name="request">What it should hold.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>What became of it, once it is durable.</returns>
        [HttpPost("holdings")]
        [Authorize(Policy = LedgerAccessPolicies.AccountWrite)]
        public Task<IActionResult> ChangeAsync(Guid tenantId, Guid accountId, [FromBody] HoldingsChangeRequest request, CancellationToken cancellationToken) =>
            this.AnswerAsync(tenantId, partition => AccountEntries.Change(partition, accountId, request, this.timeProvider.GetUtcNow()), cancellationToken);

        private async Task<IActionResult> AnswerAsync(Guid tenantId, Func<LedgerPartition, TransactionOutcome?> write, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is not { } partition || write(partition) is not { } outcome)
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
