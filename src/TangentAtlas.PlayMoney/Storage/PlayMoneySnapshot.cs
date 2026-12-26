// <copyright file="PlayMoneySnapshot.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System.Collections.Generic;

    /// <summary>Rows of the Brokerage's tables: all of them (to load), or only those changed (to save).</summary>
    /// <param name="Securities">Securities.</param>
    /// <param name="Prices">Prices.</param>
    /// <param name="Customers">Customers.</param>
    /// <param name="Accounts">Accounts.</param>
    /// <param name="Positions">Positions.</param>
    /// <param name="Orders">Orders.</param>
    /// <param name="Executions">Executions.</param>
    /// <param name="Transactions">Transactions.</param>
    /// <param name="Counters">Counters.</param>
    /// <param name="CorporateActions">The dividends and splits already applied.</param>
    public sealed record PlayMoneySnapshot(
        IReadOnlyList<SecurityRow> Securities,
        IReadOnlyList<PriceRow> Prices,
        IReadOnlyList<CustomerRow> Customers,
        IReadOnlyList<AccountRow> Accounts,
        IReadOnlyList<PositionRow> Positions,
        IReadOnlyList<OrderRow> Orders,
        IReadOnlyList<ExecutionRow> Executions,
        IReadOnlyList<TransactionRow> Transactions,
        IReadOnlyList<CounterRow> Counters,
        IReadOnlyList<CorporateActionRow> CorporateActions)
    {
        /// <summary>Gets an empty snapshot.</summary>
        public static PlayMoneySnapshot Empty { get; } = new([], [], [], [], [], [], [], [], [], []);

        /// <summary>Gets a value indicating whether it has no rows but its counters.</summary>
        public bool IsEmpty => this.Securities.Count + this.Prices.Count + this.Customers.Count + this.Accounts.Count + this.Positions.Count + this.Orders.Count + this.Executions.Count + this.Transactions.Count + this.CorporateActions.Count == 0;
    }
}
