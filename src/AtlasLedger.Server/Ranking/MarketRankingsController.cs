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
    /// <c>GET v1/tenants/{tenantId}/market/rankings</c>: the rankings the ledger has kept for an index (TA500 by market
    /// value; later others, such as a quality ranking), for a personal index's tiles and its Five Year History; and
    /// <c>…/market/rankings/indexes</c>, the indexes with rankings kept, which are what a personal index may be ranked by
    /// (founder, December 15).  Public data, the same for every tenant, behind sign-in like the market history (a tenant the
    /// caller doesn't belong to is 404).  An index with nothing kept has no rankings, not an error.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/market/rankings")]
    public sealed class MarketRankingsController : ControllerBase
    {
        /// <summary>The index ranked by full market value (the TA500 rules), the one every personal index has used so far.</summary>
        public const string TA500 = "TA500";

        /// <summary>The longest index code: <c>market.Ranking.IndexCode</c>'s length.</summary>
        public const int IndexCodeLength = 16;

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

        /// <summary>Whether a code can name an index: letters and digits, <see cref="IndexCodeLength"/> at most.</summary>
        /// <param name="code">The code.</param>
        /// <returns>True if it can.</returns>
        public static bool IsIndexCode(string code) => code.Length is > 0 and <= IndexCodeLength && code.All(char.IsAsciiLetterOrDigit);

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
            if (!IsIndexCode(code))
            {
                return this.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Not an index code.", detail: $"An index code is letters and digits, {IndexCodeLength} at most.");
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

        /// <summary>The indexes with at least one ranking kept, in order.</summary>
        /// <param name="tenantId">The caller's tenant.</param>
        /// <param name="cancellationToken">Cancels it.</param>
        /// <returns>The index codes.</returns>
        [HttpGet("indexes")]
        [Authorize(Policy = LedgerAccessPolicies.EventRead)]
        public async Task<ActionResult<MarketIndexesDto>> GetIndexesAsync(Guid tenantId, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is null)
            {
                return this.NotFound();
            }

            return new MarketIndexesDto(await this.store.ReadIndexCodesAsync(cancellationToken).ConfigureAwait(false));
        }
    }
}
