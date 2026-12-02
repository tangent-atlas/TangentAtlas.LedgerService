// <copyright file="ProposedAllocations.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.Api
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// An account's proposed allocations: what its model calls for now, not yet ordered.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="ModelId">Its model.</param>
    /// <param name="Trades">The trades.</param>
    /// <param name="IsWaiting">True when a price is missing or stale, so no trade can be proposed yet.</param>
    public sealed record ProposedAllocations(Guid AccountId, Guid ModelId, IReadOnlyList<PlannedTrade> Trades, bool IsWaiting);
}
