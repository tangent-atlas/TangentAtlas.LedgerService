// <copyright file="SampleEntryController.cs" company="Tangent Atlas">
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
    using Bellerophon.Runtime;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Puts made-up people (<see cref="SampleIdentity"/>) on the leaderboard and takes them off, for load testing.  They can't
    /// sign in, so a tool does it for them; and it does it only for them, so no tool can publish a real person's portfolio.
    /// Their scores are counted exactly as anyone's.
    /// </summary>
    [ApiController]
    [Authorize(Policy = LedgerAccessPolicies.PortfolioWrite)]
    [Route("v1/tenants/{tenantId:guid}/sample-entries/{subject}")]
    public sealed class SampleEntryController : ControllerBase
    {
        private const string Wording = "sample";

        private readonly Ledger ledger;

        private readonly ICommunityStore store;

        private readonly IOptions<ToolAccessOptions> tools;

        private readonly TimeProvider timeProvider;

        /// <summary>Initializes a new instance of the <see cref="SampleEntryController"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="store">The profiles and entries.</param>
        /// <param name="tools">The applications allowed to act as tools.</param>
        /// <param name="timeProvider">The clock.</param>
        public SampleEntryController(Ledger ledger, ICommunityStore store, IOptions<ToolAccessOptions> tools, TimeProvider timeProvider)
        {
            this.ledger = ledger;
            this.store = store;
            this.tools = tools;
            this.timeProvider = timeProvider;
        }

        /// <summary>Gives a made-up person their name and picture, and publishes their portfolio.  Doing it again changes nothing.</summary>
        /// <param name="tenantId">Their household.</param>
        /// <param name="subject">Which of them.</param>
        /// <param name="request">What others see, and the portfolio.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The entry; 403 for a caller that isn't a tool; 404 for a household without them, or without the portfolio; 409 for a name or portfolio someone else has; 422 for a name or picture that isn't allowed.</returns>
        [HttpPut]
        public async Task<ActionResult<LeaderboardEntry>> PublishAsync(Guid tenantId, string subject, [FromBody] SampleEntryRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            if (!this.IsTool())
            {
                return this.Forbid();
            }

            if (!this.Belongs(tenantId, subject, request.PortfolioId))
            {
                return this.NotFound();
            }

            var name = DisplayNameRules.Clean(request.DisplayName);
            if (DisplayNameRules.ProblemsWith(name) is { Count: > 0 } problems)
            {
                return this.NotAllowed(problems);
            }

            PngPicture? picture = null;
            if (request.Picture is { } png
                && (png.Length > ProfileController.LargestAvatar
                    || (picture = PngPicture.Decode(png, (width, height) => width == ProfileController.AvatarSide && height == ProfileController.AvatarSide)) == null))
            {
                return this.NotAllowed([$"Send a PNG, {ProfileController.AvatarSide} by {ProfileController.AvatarSide} pixels, of at most {ProfileController.LargestAvatar / 1024} KB."]);
            }

            var person = new PersonIdentity(SampleIdentity.Issuer, subject);
            var now = this.timeProvider.GetUtcNow();
            if (await this.store.SetDisplayNameAsync(person, name, now, cancellationToken).ConfigureAwait(false) is not { } profile)
            {
                return this.Problem(statusCode: StatusCodes.Status409Conflict, title: "That name is taken.", detail: "Someone has that name, or one that looks like it.");
            }

            if (picture != null && profile.AvatarId == null)
            {
                await this.store.SetAvatarAsync(person, picture.Encode(), now, cancellationToken).ConfigureAwait(false);
            }

            var (outcome, entry) = await this.store.PublishAsync(person, new LeaderboardEntry(tenantId, request.PortfolioId, now), Wording, cancellationToken).ConfigureAwait(false);
            return outcome == PublishOutcome.Published
                ? entry!
                : this.Problem(statusCode: StatusCodes.Status409Conflict, title: "That portfolio is already published.", detail: "Someone else in the household published it.");
        }

        /// <summary>Takes a made-up person off the leaderboard.  Their household is left as it is.</summary>
        /// <param name="tenantId">Their household.</param>
        /// <param name="subject">Which of them.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>204, whether or not they were on it; 403 for a caller that isn't a tool.</returns>
        [HttpDelete]
        public async Task<IActionResult> RemoveAsync(Guid tenantId, string subject, CancellationToken cancellationToken)
        {
            if (!this.IsTool())
            {
                return this.Forbid();
            }

            var person = new PersonIdentity(SampleIdentity.Issuer, subject);
            if (await this.store.FindEntryAsync(person, cancellationToken).ConfigureAwait(false) is { } entry && entry.TenantId == tenantId)
            {
                await this.store.RemoveEntryAsync(person, this.timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
            }

            return this.NoContent();
        }

        private bool IsTool() => IdentityClaims.TryGetApplication(this.User, out var application) && this.tools.Value.Allows(application);

        private bool Belongs(Guid tenantId, string subject, Guid portfolioId)
        {
            if (this.ledger.FindPartition(tenantId) is not { } partition)
            {
                return false;
            }

            lock (partition.SyncRoot)
            {
                return partition.FindUserByIdentity(SampleIdentity.Issuer, subject) != null
                    && partition.FindNode(portfolioId) is { NodeType: NodeType.Portfolio, NodeStatus: NodeStatus.Active };
            }
        }
    }
}
