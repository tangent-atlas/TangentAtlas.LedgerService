// <copyright file="RunFacts.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Orders;

    /// <summary>The facts the run reads, after the rules have fired (<see cref="PortfolioRuns"/>).</summary>
    /// <param name="Targets">The portfolios' targets.</param>
    /// <param name="Balances">The balances: one for each target with a price from the window.</param>
    /// <param name="Allocations">The computed allocations.</param>
    /// <param name="Orders">The tenant's orders.</param>
    /// <param name="Stored">The stored allocations.</param>
    /// <param name="Cleared">The clearings of failed trades.</param>
    /// <param name="Runs">Each portfolio's last run.</param>
    /// <param name="TradingAccounts">Each portfolio's trading account in each currency.</param>
    /// <param name="Accounts">The accounts.</param>
    /// <param name="Institutions">The institutions (each account's broker).</param>
    public sealed record RunFacts(
        IReadOnlyList<TargetSet> Targets,
        IReadOnlyList<Balance> Balances,
        IReadOnlyList<Allocation> Allocations,
        IReadOnlyList<OrderState> Orders,
        IReadOnlyList<TradeAllocationFact> Stored,
        IReadOnlyList<AllocationClearedEvent> Cleared,
        IReadOnlyList<PortfolioRunFact> Runs,
        IReadOnlyList<TradingAccount> TradingAccounts,
        IReadOnlyList<AccountFact> Accounts,
        IReadOnlyList<InstitutionFact> Institutions);
}
