// <copyright file="ProposedAllocations.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Orders
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// An account's proposed allocations: its share of the trades its portfolio's model calls for now.  Derived from the
    /// model, the holdings, the prices and the open orders, and kept current by the rules; never saved.  The order generator
    /// turns them into orders.
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="ModelId">Its model.</param>
    /// <param name="Trades">The trades, none when the portfolio is where its model wants it.</param>
    /// <param name="IsWaiting">True when a price (or the thermostat's share) is missing or stale in a currency the model
    /// names, so that currency's trades can't be proposed yet.</param>
    public sealed record ProposedAllocations(Guid AccountId, Guid ModelId, IReadOnlyList<PlannedTrade> Trades, bool IsWaiting);
}
