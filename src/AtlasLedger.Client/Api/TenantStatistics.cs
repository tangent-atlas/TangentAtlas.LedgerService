// <copyright file="TenantStatistics.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A tenant's account statistics.
    /// </summary>
    /// <param name="AsOf">When the rules derived them.</param>
    /// <param name="Accounts">Each account.</param>
    public sealed record TenantStatistics(DateTimeOffset AsOf, IReadOnlyList<AccountStatistics> Accounts);
}
