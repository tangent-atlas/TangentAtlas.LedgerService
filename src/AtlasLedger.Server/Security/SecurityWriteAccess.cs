// <copyright file="SecurityWriteAccess.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Security
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using Bellerophon.Runtime;
    using Microsoft.AspNetCore.Authorization;
    using Microsoft.AspNetCore.Http;
    using Microsoft.AspNetCore.Mvc;
    using Microsoft.AspNetCore.Mvc.Filters;
    using Microsoft.Extensions.Options;

    /// <summary>
    /// Keeps what a security is to tools, once it is there.  Its symbol says which prices value it and its factors multiply
    /// them, so changing either would change the worth and the returns of everything that holds it, as far back as it is
    /// measured.  A person adds a security new, its symbols in the same batch as its node, and changes nothing after that.
    /// An account's number at its custodian is a symbol too, but prices nothing: a person may add one at any time.
    /// </summary>
    /// <param name="tools">The applications allowed to act as tools.</param>
    /// <param name="json">How a batch's rows are read.</param>
    /// <param name="authorization">Says whether the caller may write to the tenant at all.</param>
    public sealed class SecurityWriteAccess(IOptions<ToolAccessOptions> tools, IOptions<JsonOptions> json, IAuthorizationService authorization) : IAsyncActionFilter
    {
        /// <inheritdoc/>
        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(next);
            var isRefused = context.Controller switch
            {
                AssetController or SymbolController => !HttpMethods.IsGet(context.HttpContext.Request.Method) && !this.IsTool(context),
                LedgerBatchController => context.ActionArguments.Values.OfType<BatchRequest>().FirstOrDefault() is { } batch && !this.IsTool(context) && this.ChangesASecurity(batch) && await this.MayWriteAsync(context).ConfigureAwait(false),
                _ => false,
            };
            if (isRefused)
            {
                context.Result = new ForbidResult();
                return;
            }

            await next().ConfigureAwait(false);
        }

        private bool IsTool(ActionExecutingContext context) =>
            IdentityClaims.TryGetApplication(context.HttpContext.User, out var application) && tools.Value.Allows(application);

        // A batch is authorized inside its action.  Someone who may not write to the tenant gets that answer (404 to a
        // non-member), not this one.
        private async Task<bool> MayWriteAsync(ActionExecutingContext context) =>
            (await authorization.AuthorizeAsync(context.HttpContext.User, context.HttpContext, LedgerAccessPolicies.AssetWrite).ConfigureAwait(false)).Succeeded;

        private bool ChangesASecurity(BatchRequest batch)
        {
            var added = new HashSet<Guid>();
            foreach (var operation in batch.Operations)
            {
                if (operation.Table is "Asset" or "Symbol" && operation.Action != BatchAction.Insert)
                {
                    return true;
                }

                if (operation.Action != BatchAction.Insert)
                {
                    continue;
                }

                if (operation.Table == "Node")
                {
                    added.Add(this.Read<NodeDto>(operation).NodeId);
                }
                else if (operation.Table == "Symbol" && this.Read<SymbolDto>(operation) is var symbol && symbol.Scheme != SymbolScheme.Custodian && !added.Contains(symbol.NodeId))
                {
                    return true;   // another name for something already there could price it differently
                }
            }

            return false;
        }

        private T Read<T>(BatchOperation operation)
            where T : class => BatchReader.Row<T>(operation, json.Value.JsonSerializerOptions);
    }
}
