// <copyright file="AccountStatisticsDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System.Collections.Generic;

    /// <summary>
    /// One account's statistics, and its days if asked for.
    /// </summary>
    /// <param name="Statistics">The statistics.</param>
    /// <param name="Days">Each market day's value, flow and return; null unless asked for.</param>
    public sealed record AccountStatisticsDto(AccountStatistics Statistics, IReadOnlyList<AccountDay>? Days);
}
