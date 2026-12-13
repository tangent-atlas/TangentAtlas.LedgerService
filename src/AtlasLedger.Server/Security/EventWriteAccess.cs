// <copyright file="EventWriteAccess.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Security
{
    using System;
    using AtlasLedger.Model.Primary;
    using Bellerophon.Runtime;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.Extensions.DependencyInjection;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Keeps writing to the event log to tools.  Holdings, orders and fills are whatever the log says, so a person's token
    /// never appends to it, whatever scopes it carries; what a person may do (clear a failed trade, enter a Play Money
    /// account's balance or holdings) has a request of its own, and the server writes the event.
    /// </summary>
    public static class EventWriteAccess
    {
        /// <summary>
        /// Adds to the generated policy for writing events that the caller is an allowed tool acting as itself.  Everything
        /// that takes events from outside asks that one policy: the events endpoint, the Event table's own, and the batch.
        /// </summary>
        /// <param name="services">The services; the ledger's policies are already added.</param>
        /// <returns>The same services, for chaining.</returns>
        public static IServiceCollection AddEventWritesForToolsOnly(this IServiceCollection services)
        {
            services.AddOptions<AuthorizationOptions>().PostConfigure<IOptions<ToolAccessOptions>>((options, tools) =>
            {
                var generated = options.GetPolicy(LedgerAccessPolicies.EventWrite)
                    ?? throw new InvalidOperationException($"There is no {LedgerAccessPolicies.EventWrite} policy to restrict: the ledger's access policies must be added first.");
                options.AddPolicy(LedgerAccessPolicies.EventWrite, policy => policy
                    .Combine(generated)
                    .RequireAssertion(context => IdentityClaims.TryGetApplication(context.User, out var application) && tools.Value.Allows(application)));
            });
            return services;
        }
    }
}
