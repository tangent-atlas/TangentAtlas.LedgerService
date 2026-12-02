// <copyright file="ISecurityListSource.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Where the list of US securities comes from.
    /// </summary>
    public interface ISecurityListSource
    {
        /// <summary>
        /// Every security listed on a US exchange that the site offers: shares and exchange-traded funds on the national
        /// exchanges (not over the counter).
        /// </summary>
        /// <param name="cancellationToken">Cancels the request.</param>
        /// <returns>The list.</returns>
        Task<IReadOnlyList<ListedSecurity>> GetUsAsync(CancellationToken cancellationToken);
    }
}
