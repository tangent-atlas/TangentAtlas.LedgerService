// <copyright file="PersonDetailsController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Server.Community;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// A person's own details, read and changed by nobody else.  The identification numbers go in and don't come out: an
    /// answer has only their endings.  404 while the server doesn't keep them, and for a tool, which is nobody.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/me/details")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public sealed class PersonDetailsController : ControllerBase
    {
        private readonly PersonDetailsService service;

        private readonly PersonDetailsOptions options;

        private readonly TimeProvider timeProvider;

        /// <summary>Initializes a new instance of the <see cref="PersonDetailsController"/> class.</summary>
        /// <param name="service">The details.</param>
        /// <param name="options">Whether they are kept.</param>
        /// <param name="timeProvider">The clock.</param>
        public PersonDetailsController(PersonDetailsService service, IOptions<PersonDetailsOptions> options, TimeProvider timeProvider)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.service = service;
            this.options = options.Value;
            this.timeProvider = timeProvider;
        }

        /// <summary>Gets the caller's details.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The details; empty, version 0, before they give any.</returns>
        [HttpGet]
        [Authorize(Policy = CommunityAccess.Read)]
        public async Task<ActionResult<PersonDetails>> GetAsync(CancellationToken cancellationToken) =>
            this.options.Enabled && this.User.TryGetPerson(out var person)
                ? PersonDetailsRules.Mask(await this.service.ReadAsync(person.Value, cancellationToken).ConfigureAwait(false))
                : this.NotFound();

        /// <summary>Replaces the caller's details.  A number left out stays as it is while its kind does.</summary>
        /// <param name="details">The details, whole, with the version they were changed from.</param>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The details as kept; 409 if they have changed since; 422 with the reasons if they can't be kept.</returns>
        [HttpPut]
        [Authorize(Policy = CommunityAccess.Write)]
        [RequestSizeLimit(64 * 1024)]
        public async Task<ActionResult<PersonDetails>> SetAsync([FromBody] PersonDetails details, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(details);
            if (!this.options.Enabled || !this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            var current = await this.service.ReadAsync(person.Value, cancellationToken).ConfigureAwait(false);
            var changed = PersonDetailsRules.Merge(PersonDetailsRules.Clean(details), current);
            if (PersonDetailsRules.ProblemsWith(changed, DateOnly.FromDateTime(this.timeProvider.GetUtcNow().UtcDateTime)) is { Count: > 0 } problems)
            {
                return this.NotAllowed(problems);
            }

            return await this.service.SaveAsync(person.Value, changed, cancellationToken).ConfigureAwait(false) is { } kept
                ? PersonDetailsRules.Mask(kept)
                : this.Problem(statusCode: StatusCodes.Status409Conflict, title: "Changed since.", detail: "Your details were changed somewhere else. Reload the page and try again.");
        }
    }
}
