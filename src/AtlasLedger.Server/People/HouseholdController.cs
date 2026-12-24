// <copyright file="HouseholdController.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.People
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Community;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Gives a new customer their household.  It is the one way a person makes a tenant, and they can make only their own:
    /// anyone who already belongs to a household is told which, and nothing is made.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("v1/me/household")]
    public sealed class HouseholdController : ControllerBase
    {
        private readonly Ledger ledger;

        private readonly HouseholdOptions options;

        /// <summary>Initializes a new instance of the <see cref="HouseholdController"/> class.</summary>
        /// <param name="ledger">The ledger.</param>
        /// <param name="options">Whether households are given.</param>
        public HouseholdController(Ledger ledger, IOptions<HouseholdOptions> options)
        {
            ArgumentNullException.ThrowIfNull(options);
            this.ledger = ledger;
            this.options = options.Value;
        }

        /// <summary>Makes the caller's household, if they have none.</summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>
        /// The household, once it is durable; 404 while the server gives none, and for a tool, which is nobody; 409 for someone
        /// who was taken out of the household made for them.
        /// </returns>
        [HttpPut]
        [Authorize(Policy = CommunityAccess.Write)]
        public async Task<ActionResult<HouseholdDto>> SetAsync(CancellationToken cancellationToken)
        {
            if (!this.options.Enabled || !this.User.TryGetPerson(out var person))
            {
                return this.NotFound();
            }

            var (issuer, subject) = (person.Value.Issuer, person.Value.Subject);
            if (this.ledger.TenantsOf(issuer, subject) is { Count: > 0 } tenants)
            {
                return new HouseholdDto(tenants[0]);
            }

            var partition = this.ledger.GetPartition(NewHousehold.TenantOf(person.Value));
            long sequence;
            lock (partition.SyncRoot)
            {
                if (partition.FindUserByIdentity(issuer, subject) is { } user)
                {
                    sequence = user.RowVersion;   // a second sign-in got here first
                }
                else if (partition.Nodes.Count > 0)
                {
                    return this.Conflict("You were taken out of this household.");
                }
                else
                {
                    sequence = NewHousehold.Write(partition, person.Value);
                }
            }

            await partition.WaitUntilDurableAsync(sequence, cancellationToken).ConfigureAwait(false);
            return new HouseholdDto(partition.TenantId);
        }
    }
}
