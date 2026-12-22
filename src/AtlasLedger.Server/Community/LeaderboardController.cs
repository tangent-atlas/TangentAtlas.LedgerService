// <copyright file="LeaderboardController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>The leaderboard: what people have made public, to anyone signed in.</summary>
    [ApiController]
    [Authorize]
    public sealed class LeaderboardController : ControllerBase
    {
        private readonly Ledger ledger;

        private readonly ICommunityStore store;

        /// <summary>Initializes a new instance of the <see cref="LeaderboardController"/> class.</summary>
        /// <param name="ledger">The ledger, for what the published portfolios are called now.</param>
        /// <param name="store">The boards.</param>
        public LeaderboardController(Ledger ledger, ICommunityStore store)
        {
            this.ledger = ledger;
            this.store = store;
        }

        /// <summary>
        /// Gets the latest board.  An entry is on it from the moment it is published, with no figures until the next board, and
        /// off it from the moment it is taken down.
        /// </summary>
        /// <param name="page">Which page, from 1.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The page; one past the end has no rows.</returns>
        [HttpGet("v1/leaderboard")]
        [Authorize(Policy = CommunityAccess.Read)]
        public async Task<ActionResult<Leaderboard>> GetAsync([FromQuery][Range(1, 1_000_000)] int page = 1, CancellationToken cancellationToken = default)
        {
            var (board, standings) = await this.store.ReadBoardAsync(cancellationToken).ConfigureAwait(false);
            var rows = LeaderboardRules.Rank([.. standings.Select(standing => standing with { Entry = this.Named(standing.Entry) })]);
            var profile = this.User.TryGetPerson(out var person) ? await this.store.FindProfileAsync(person.Value, cancellationToken).ConfigureAwait(false) : null;
            return new Leaderboard(
                board?.Date,
                rows.Count,
                [.. rows.Skip((page - 1) * LeaderboardRules.PageSize).Take(LeaderboardRules.PageSize)],
                rows.FirstOrDefault(row => row.ProfileId == profile?.ProfileId));
        }

        /// <summary>
        /// An entry with the display name its portfolio has now.  It keeps the one it was published with while its household
        /// isn't loaded, or if the new one can't be shown to others.
        /// </summary>
        private LeaderboardEntry Named(LeaderboardEntry entry)
        {
            string? displayName = null;
            if (this.ledger.FindPartition(entry.TenantId) is { IsFaulted: false } partition)
            {
                lock (partition.SyncRoot)
                {
                    displayName = partition.FindNode(entry.PortfolioId)?.DisplayName;
                }
            }

            var name = DisplayNameRules.Clean(displayName);
            return DisplayNameRules.ProblemsWith(name).Count == 0 ? entry with { PublicName = name } : entry;
        }
    }
}
