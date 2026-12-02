// <copyright file="StatisticsDto.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A tenant's account statistics, as the rules derived them.
    /// </summary>
    /// <param name="AsOf">When the rules derived them.</param>
    /// <param name="Accounts">Each account held somewhere.</param>
    public sealed record StatisticsDto(DateTimeOffset AsOf, IReadOnlyList<AccountStatisticsDto> Accounts);
}
