// <copyright file="SecuritiesController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// A listed security, as the search returns it.
    /// </summary>
    /// <param name="Code">Its ticker.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="AssetType">A company's shares (Equity) or a fund.</param>
    /// <param name="Exchange">Its exchange.</param>
    /// <param name="Currency">The currency it trades in.</param>
    public sealed record ListedSecurityDto(string Code, string Name, AssetType AssetType, string Exchange, string Currency);

    /// <summary>
    /// The securities a person can add to a portfolio: the server's US list, searched under the tenant's route (the list is
    /// the same for every tenant; the route keeps the caller to a tenant they belong to).
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/securities")]
    public sealed class SecuritiesController : ControllerBase
    {
        /// <summary>The most tickers one lookup names.</summary>
        public const int MaximumCodes = 100;

        private readonly Ledger ledger;

        private readonly SecurityList list;

        /// <summary>
        /// Initializes a new instance of the <see cref="SecuritiesController"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="list">The server's US list.</param>
        public SecuritiesController(Ledger ledger, SecurityList list)
        {
            this.ledger = ledger;
            this.list = list;
        }

        /// <summary>
        /// Searches the list (q), or looks tickers up (codes, comma-separated).  Empty while the list isn't loaded.
        /// </summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="q">What was typed.</param>
        /// <param name="codes">Tickers to look up.</param>
        /// <param name="take">The most matches (at most <see cref="SecurityList.MostResults"/>).</param>
        /// <returns>The securities.</returns>
        [HttpGet]
        [Authorize(Policy = LedgerAccessPolicies.EventRead)]
        public ActionResult<IReadOnlyList<ListedSecurityDto>> Get(Guid tenantId, [FromQuery] string? q, [FromQuery] string? codes, [FromQuery] int take = 8)
        {
            if (this.ledger.FindPartition(tenantId) is null)
            {
                return this.NotFound();
            }

            var asked = (codes ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (asked.Length > MaximumCodes)
            {
                return this.BadRequest($"Name at most {MaximumCodes} tickers.");
            }

            var found = asked.Length > 0 ? this.list.Find(asked) : this.list.Search(q, Math.Clamp(take, 1, SecurityList.MostResults));
            return this.Ok(found.Select(security => new ListedSecurityDto(security.Code, security.Name, security.AssetType, security.Exchange, security.Currency)).ToArray());
        }
    }
}
