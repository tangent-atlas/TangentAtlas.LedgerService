// <copyright file="FundamentalsController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;
    using System.Net.Http;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;

    /// <summary>
    /// A security's fundamentals (the holding page; founder, December 11), under the tenant's route: the data is the
    /// server's, the same for every tenant; the route keeps the caller to a tenant they belong to.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/tenants/{tenantId:guid}/securities/{ticker}/fundamentals")]
    public sealed partial class FundamentalsController : ControllerBase
    {
        private readonly Ledger ledger;

        private readonly FundamentalsBook? book;

        /// <summary>
        /// Initializes a new instance of the <see cref="FundamentalsController"/> class.
        /// </summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="services">The services: the fundamentals, when the vendor's token is set.</param>
        public FundamentalsController(Ledger ledger, IServiceProvider services)
        {
            ArgumentNullException.ThrowIfNull(services);
            this.ledger = ledger;
            this.book = services.GetService(typeof(FundamentalsBook)) as FundamentalsBook;
        }

        /// <summary>Gets a US security's fundamentals.</summary>
        /// <param name="tenantId">The tenant.</param>
        /// <param name="ticker">Its ticker.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>Its fundamentals; 404 when the vendor has none; 503 when the vendor can't be asked.</returns>
        [HttpGet]
        [Authorize(Policy = LedgerAccessPolicies.EventRead)]
        public async Task<ActionResult<SecurityFundamentalsDto>> GetAsync(Guid tenantId, string ticker, CancellationToken cancellationToken)
        {
            if (this.ledger.FindPartition(tenantId) is null)
            {
                return this.NotFound();
            }

            if (!Ticker().IsMatch(ticker ?? string.Empty))
            {
                return this.BadRequest("Name a ticker: letters, digits, a dot or a dash.");
            }

            if (this.book is null)
            {
                return this.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "No fundamentals.", detail: "The vendor's token isn't set on this server.");
            }

            try
            {
                return await this.book.GetAsync(ticker!, cancellationToken).ConfigureAwait(false) is { } fundamentals
                    ? this.Ok(fundamentals)
                    : this.NotFound();
            }
            catch (Exception exception) when (exception is InvalidOperationException or HttpRequestException)
            {
                return this.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "No fundamentals.", detail: exception.Message);
            }
        }

        [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9.-]{0,15}$")]
        private static partial Regex Ticker();
    }
}
