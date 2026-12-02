// <copyright file="MarketRankingsController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Ranking
{
    using System;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// <c>GET v1/tenants/{tenantId}/market/rankings</c>: the rankings the ledger has kept for an index (TA500), for a
    /// personal index's tiles and its Five Year History.  Public data, the same for every tenant, behind sign-in like the
    /// market history (a tenant the caller doesn't belong to is 404).
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/market/rankings")]
    public sealed class MarketRankingsController : ControllerBase
    {
        /// <summary>The index the ledger ranks.</summary>
        public const string TA500 = "TA500";

        private readonly Ledger ledger;
        private readonly IRankingStore store;

        /// <summary>Initializes a new instance of the <see cref="MarketRankingsController"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="store">Where the rankings are kept.</param>
        public MarketRankingsController(Ledger ledger, IRankingStore store)
        {
            this.ledger = ledger;
            this.store = store;
        }

        /// <summary>Every kept ranking of an index, oldest first.</summary>
        /// <param name="tenantId">The caller's tenant.</param>
        /// <param name="index">The index; TA500 if none.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>The rankings.</returns>
        [HttpGet]
        [Authorize(Policy = LedgerAccessPolicies.EventRead)]
        public async Task<ActionResult<MarketRankingsDto>> GetAsync(Guid tenantId, [FromQuery] string? index, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is null)
            {
                return this.NotFound();
            }

            var code = string.IsNullOrWhiteSpace(index) ? TA500 : index.Trim().ToUpperInvariant();
            if (code != TA500)
            {
                return this.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Unknown index.", detail: $"The ledger ranks {TA500} only.");
            }

            var rankings = await this.store.ReadAsync(code, cancellationToken).ConfigureAwait(false);
            return new MarketRankingsDto(
                code,
                [
                    .. rankings.Select(ranking => new MarketRankingDto(
                        ranking.RankingDay,
                        ranking.TradingDay,
                        [.. ranking.Companies.Select(company => new MarketRankedCompanyDto(company.Rank, company.Code, company.Name, company.Exchange, company.MarketValue))])),
                ]);
        }
    }
}
