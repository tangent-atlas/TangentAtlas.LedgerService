// <copyright file="FailedTradesController.cs" company="Tangent Atlas">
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
    using Bellerophon.Runtime;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Clears a trade that didn't fill (state-machine design §15).  The caller names the trade and nothing else: that it
    /// failed, who cleared it and when are the server's to say.  The rules then discard it, both legs.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/failed-trades/{tradeAllocationId:guid}/clear")]
    public sealed class FailedTradesController : ControllerBase
    {
        private readonly Ledger ledger;

        private readonly TimeProvider timeProvider;

        private readonly ToolAccessOptions tools;

        /// <summary>
        /// Initializes a new instance of the <see cref="FailedTradesController"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="timeProvider">The clock.</param>
        /// <param name="tools">The allowed tools.</param>
        public FailedTradesController(Ledger ledger, TimeProvider timeProvider, IOptions<ToolAccessOptions> tools)
        {
            ArgumentNullException.ThrowIfNull(tools);
            this.ledger = ledger;
            this.timeProvider = timeProvider;
            this.tools = tools.Value;
        }

        /// <summary>Clears a failed trade.</summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="tradeAllocationId">The trade.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>204 once the clear is durable (or was already made); 404 for a trade the tenant doesn't have; 409 for one that hasn't failed.</returns>
        [HttpPost]
        [Authorize(Policy = LedgerAccessPolicies.TradeAllocationWrite)]
        public async Task<IActionResult> ClearAsync(Guid tenantId, Guid tradeAllocationId, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is not { } partition)
            {
                return this.NotFound();
            }

            var isTool = IdentityClaims.TryGetApplication(this.User, out var application) && this.tools.Allows(application);
            var eventId = SecurityKeys.Named("AllocationCleared", tradeAllocationId);
            long sequence;
            lock (partition.SyncRoot)
            {
                Guid? userId = null;
                if (!isTool)
                {
                    if (!IdentityClaims.TryGetIdentity(this.User, out var issuer, out var subject) || partition.FindUserByIdentity(issuer, subject) is not { } user)
                    {
                        return this.NotFound();
                    }

                    userId = user.UserId;
                }

                if (partition.FindEvent(eventId) is { } cleared)
                {
                    sequence = cleared.RowVersion;
                }
                else if (partition.FindTradeAllocation(tradeAllocationId) is not { } trade)
                {
                    return this.NotFound();
                }
                else if (trade.Status != TradeAllocationStatus.Failed)
                {
                    return this.Conflict("Only a trade that failed is cleared.");
                }
                else
                {
                    using var transaction = partition.BeginTransaction();
                    transaction.InsertEvent(EventRows.Row(
                        new AllocationClearedEvent { TradeAllocationId = tradeAllocationId, UserId = userId },
                        eventId,
                        isTool ? EventSource.Operator : EventSource.Customer,
                        $"clear-{tradeAllocationId:N}",
                        this.timeProvider.GetUtcNow(),
                        correlationId: trade.OrderId));
                    sequence = transaction.Commit();
                }
            }

            await partition.WaitUntilDurableAsync(sequence, cancellationToken).ConfigureAwait(false);
            return this.NoContent();
        }
    }
}
