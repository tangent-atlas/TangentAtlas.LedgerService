// <copyright file="LeaderboardEntryController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// Publishes a person's portfolio to the leaderboard, and takes it down.  Publishing is inside the tenant, where the ledger
    /// checks that the person belongs; seeing and removing are not, so someone who has left a household can still take down what
    /// they published from it.
    /// </summary>
    [ApiController]
    [Authorize]
    public sealed class LeaderboardEntryController : ControllerBase
    {
        private const int LongestWording = 32;

        private readonly Ledger ledger;

        private readonly ICommunityStore store;

        private readonly TimeProvider timeProvider;

        /// <summary>Initializes a new instance of the <see cref="LeaderboardEntryController"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="store">The entries.</param>
        /// <param name="timeProvider">The clock.</param>
        public LeaderboardEntryController(Ledger ledger, ICommunityStore store, TimeProvider timeProvider)
        {
            this.ledger = ledger;
            this.store = store;
            this.timeProvider = timeProvider;
        }

        /// <summary>Gets the portfolio the caller has published.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The entry; 404 for a caller with none, a tool included.</returns>
        [HttpGet("v1/me/leaderboard-entry")]
        [Authorize(Policy = CommunityAccess.Read)]
        public async Task<ActionResult<LeaderboardEntry>> GetAsync(CancellationToken cancellationToken) =>
            this.User.TryGetPerson(out var person) && await this.store.FindEntryAsync(person.Value, cancellationToken).ConfigureAwait(false) is { } entry
                ? entry
                : this.NotFound();

        /// <summary>Publishes a portfolio, in place of any other the caller had published, in this household or another.</summary>
        /// <param name="tenantId">The household.</param>
        /// <param name="request">The portfolio, and what to call it.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The entry; 404 for a caller with no user row there, or a portfolio it doesn't have open; 409 if someone else published it; 422, with the reasons, for a name that isn't allowed or a caller with no profile.</returns>
        [HttpPut("v1/tenants/{tenantId:guid}/leaderboard-entry")]
        [Authorize(Policy = LedgerAccessPolicies.PortfolioWrite)]
        public async Task<ActionResult<LeaderboardEntry>> PublishAsync(Guid tenantId, [FromBody] PublishPortfolioRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (this.ledger.FindPartition(tenantId) is not { } partition || !this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            lock (partition.SyncRoot)
            {
                if (partition.FindUserByIdentity(person.Value.Issuer, person.Value.Subject) == null || partition.FindNode(request.PortfolioId) is not { NodeType: NodeType.Portfolio, NodeStatus: NodeStatus.Active })
                {
                    return this.NotFound();
                }
            }

            var publicName = DisplayNameRules.Clean(request.PublicName);
            if (DisplayNameRules.ProblemsWithPortfolioName(publicName) is { Count: > 0 } problems)
            {
                return this.NotAllowed(problems);
            }

            if (string.IsNullOrWhiteSpace(request.Wording) || request.Wording.Length > LongestWording)
            {
                return this.NotAllowed(["Say which wording was agreed to."]);
            }

            var requested = new LeaderboardEntry(tenantId, request.PortfolioId, publicName, this.timeProvider.GetUtcNow());
            var (outcome, entry) = await this.store.PublishAsync(person.Value, requested, request.Wording, cancellationToken).ConfigureAwait(false);
            return outcome switch
            {
                PublishOutcome.NoProfile => this.NotAllowed(["Choose a display name first."]),
                PublishOutcome.PublishedByAnother => this.Problem(statusCode: StatusCodes.Status409Conflict, title: "That portfolio is already published.", detail: "Someone else in your household published it."),
                _ => entry!,
            };
        }

        /// <summary>Takes the caller's entry down.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>204, whether or not there was one.</returns>
        [HttpDelete("v1/me/leaderboard-entry")]
        [Authorize(Policy = CommunityAccess.Write)]
        public async Task<IActionResult> RemoveAsync(CancellationToken cancellationToken)
        {
            if (!this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            await this.store.RemoveEntryAsync(person.Value, this.timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            return this.NoContent();
        }
    }
}
