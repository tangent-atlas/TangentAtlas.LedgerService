// <copyright file="CommunityAccess.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Community
{
    using System.Collections.Generic;
    using System.Diagnostics.CodeAnalysis;
    using System.Security.Claims;
    using Bellerophon.Runtime;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.Extensions.DependencyInjection;

    /// <summary>
    /// Who may use the routes outside a tenant.  They ask for the same permissions as the ledger's own, but there is no tenant
    /// to be a member of: the person comes from the token, and reaches only what is theirs or already public.
    /// </summary>
    public static class CommunityAccess
    {
        /// <summary>Reading one's own profile and entry, and what others have made public: requires Ledger.Read.</summary>
        public const string Read = "Community:Read";

        /// <summary>Changing one's own profile and entry: requires Ledger.Write.</summary>
        public const string Write = "Community:Write";

        /// <summary>Adds the policies.</summary>
        /// <param name="services">The services.</param>
        /// <returns>The same services, for chaining.</returns>
        public static IServiceCollection AddCommunityAccess(this IServiceCollection services) =>
            services.Configure<AuthorizationOptions>(options =>
            {
                Add(options, Read, "Ledger.Read");
                Add(options, Write, "Ledger.Write");
            });

        /// <summary>Gets the person a token is for.</summary>
        /// <param name="user">The caller.</param>
        /// <param name="person">The person.</param>
        /// <returns>False for a tool acting as itself, which is nobody and has no profile.</returns>
        internal static bool TryGetPerson(this ClaimsPrincipal user, [NotNullWhen(true)] out PersonIdentity? person)
        {
            // An application's token has an object ID too (its service principal's), so having an identity isn't being a person.
            person = !IdentityClaims.TryGetApplication(user, out _) && IdentityClaims.TryGetIdentity(user, out var issuer, out var subject) ? new PersonIdentity(issuer, subject) : null;
            return person != null;
        }

        /// <summary>Answers 422 with the reasons a request can't be done, in words for the person.</summary>
        /// <param name="controller">The controller answering.</param>
        /// <param name="reasons">The reasons.</param>
        /// <returns>The answer.</returns>
        internal static ObjectResult NotAllowed(this ControllerBase controller, IReadOnlyList<string> reasons) =>
            controller.Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "That can't be used.", detail: string.Join(' ', reasons));

        private static void Add(AuthorizationOptions options, string name, string scope) =>
            options.AddPolicy(name, policy => policy.RequireAuthenticatedUser().RequireAssertion(context => ScopeClaims.HasAny(context.User, scope)));
    }
}
