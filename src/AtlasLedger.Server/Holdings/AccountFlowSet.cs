// <copyright file="AccountFlowSet.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// What has been paid into an account, in each currency it was paid in (<c>currency-design.md</c>): an account has no
    /// currency of its own, so nothing is converted.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="Flows">Each currency's net contributions, in order of currency.</param>
    public sealed record AccountFlowSet(Guid AccountId, IReadOnlyList<AccountFlow> Flows);
}
