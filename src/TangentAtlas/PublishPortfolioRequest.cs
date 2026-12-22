// <copyright file="PublishPortfolioRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>Publishes a portfolio to the leaderboard (<c>PUT v1/tenants/{tenantId}/leaderboard-entry</c>).</summary>
    /// <param name="PortfolioId">The portfolio.</param>
    /// <param name="PublicName">What the leaderboard calls it.  Always sent, never assumed from the portfolio's own name, which may say too much ("Smith Family IRA").</param>
    /// <param name="Wording">Which version of the publish dialog's wording the person agreed to, kept in the consent log.</param>
    public sealed record PublishPortfolioRequest(Guid PortfolioId, string PublicName, string Wording);
}
