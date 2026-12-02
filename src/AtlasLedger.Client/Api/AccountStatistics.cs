// <copyright file="AccountStatistics.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System.Collections.Generic;

    /// <summary>
    /// One account's statistics, and its days if asked for.
    /// </summary>
    /// <param name="Statistics">The statistics.</param>
    /// <param name="Days">Its days, or null.</param>
    public sealed record AccountStatistics(AccountPerformance Statistics, IReadOnlyList<AccountDay>? Days);
}
