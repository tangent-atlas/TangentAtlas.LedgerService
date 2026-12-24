// <copyright file="PortfolioRuns.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Orders;

    /// <summary>
    /// The run (state-machine design §15), taken after the rules fire, on the facts they settled on.  First the stored
    /// allocations are brought up to date with their orders: a filled one is deleted (the broker's records and our order
    /// events are the record of the trade), one whose order ended short of filling is failed, one whose order is at the
    /// broker is executing, and a failed one the person or the operator cleared is deleted.  Then each portfolio, once a day
    /// in each currency: while its broker's window is open and every holding it targets has a price, its day's trades are
    /// decided and stored with their orders, in one transaction; past the cutoff, one still out of balance and undecided has
    /// missed the close.  A decision already stored today is never made again, after a restart included.
    /// </summary>
    public static class PortfolioRuns
    {
        /// <summary>The key of a stored allocation: one per portfolio, account, asset, side and trading day.</summary>
        /// <param name="portfolioId">The portfolio.</param>
        /// <param name="key">The account, asset and side.</param>
        /// <param name="day">The trading day.</param>
        /// <returns>The key.</returns>
        public static Guid IdOf(Guid portfolioId, OrderKey key, DateOnly day)
        {
            ArgumentNullException.ThrowIfNull(key);
            return SecurityKeys.Named("TradeAllocation", portfolioId, key.AccountId, key.AssetId, key.Side, day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>A stored allocation's shares filled so far: its order's fills for its account.</summary>
        /// <param name="allocation">The stored allocation.</param>
        /// <param name="order">Its order, if known.</param>
        /// <returns>The shares filled.</returns>
        public static decimal FilledOf(TradeAllocationFact allocation, OrderState? order)
        {
            ArgumentNullException.ThrowIfNull(allocation);
            return order?.Legs.Where(leg => leg.AssetId == allocation.AssetId).SelectMany(leg => leg.Allocations).Where(item => item.AccountId == allocation.AccountId).Sum(item => item.Filled) ?? allocation.Filled;
        }

        /// <summary>A stored allocation's status from its order.</summary>
        /// <param name="allocation">The stored allocation.</param>
        /// <param name="order">Its order, if known.</param>
        /// <param name="filled">The shares filled.</param>
        /// <returns>The status.</returns>
        public static TradeAllocationStatus StatusOf(TradeAllocationFact allocation, OrderState? order, decimal filled)
        {
            ArgumentNullException.ThrowIfNull(allocation);
            if (allocation.Status == TradeAllocationStatus.Failed || order is null)
            {
                return allocation.Status;   // a failure stays until it is cleared
            }

            if (order.BrokerOrders.Count > 0 && !order.IsWorking && filled < allocation.Quantity)
            {
                return TradeAllocationStatus.Failed;   // rejected, cancelled, expired, or the rest of a partial fill
            }

            return order.BrokerOrders.Any(broker => broker.Status is BrokerOrderStatus.Working or BrokerOrderStatus.PartiallyFilled)
                ? TradeAllocationStatus.Executing
                : TradeAllocationStatus.Open;
        }

        /// <summary>The shares a stored allocation still stands for, signed (a sale negative): what a failed one holds back from trading again.</summary>
        /// <param name="allocation">The stored allocation.</param>
        /// <returns>The signed shares.</returns>
        public static decimal RemainingOf(TradeAllocationFact allocation)
        {
            ArgumentNullException.ThrowIfNull(allocation);
            return (allocation.Side == OrderSide.Buy ? 1m : -1m) * Math.Max(0m, allocation.Quantity - allocation.Filled);
        }

        /// <summary>What the run changes this cycle.</summary>
        /// <param name="now">The time.</param>
        /// <param name="isTradingOn">Whether the tenant's trading switch is on.</param>
        /// <param name="schedule">Each broker's run and cutoff.</param>
        /// <param name="facts">The facts the rules settled on.</param>
        /// <returns>The changes.</returns>
        public static RunChanges Of(DateTimeOffset now, bool isTradingOn, TradingSchedule schedule, RunFacts facts)
        {
            ArgumentNullException.ThrowIfNull(schedule);
            ArgumentNullException.ThrowIfNull(facts);
            var orders = facts.Orders.GroupBy(order => order.OrderId).ToDictionary(group => group.Key, group => group.First());
            var cleared = facts.Cleared.Select(item => item.TradeAllocationId).ToHashSet();

            // The stored allocations, brought up to date with their orders.
            var updated = new List<TradeAllocation>();
            var deleted = new List<(Guid Id, long RowVersion)>();
            foreach (var stored in facts.Stored)
            {
                var order = orders.GetValueOrDefault(stored.OrderId);
                var filled = FilledOf(stored, order);
                var status = StatusOf(stored, order, filled);
                if (filled >= stored.Quantity || (status == TradeAllocationStatus.Failed && cleared.Contains(stored.TradeAllocationId)))
                {
                    deleted.Add((stored.TradeAllocationId, stored.RowVersion));
                }
                else if (filled != stored.Filled || status != stored.Status)
                {
                    var row = RowOf(stored);
                    row.Filled = filled;
                    row.Status = status;
                    updated.Add(row);
                }
            }

            // The runs: once a day per portfolio and currency.
            var institutions = facts.Institutions.ToDictionary(institution => institution.InstitutionId);
            var sources = facts.Accounts.Where(account => account.InstitutionId is { } id && institutions.ContainsKey(id)).ToDictionary(account => account.AccountId, account => institutions[account.InstitutionId!.Value].Source);
            var runs = facts.Runs.ToDictionary(run => (run.PortfolioId, run.Currency));
            var priced = facts.Balances.Select(balance => (balance.PortfolioId, balance.Currency, balance.AssetId)).ToHashSet();
            var inserted = new List<RunDecision>();
            var recorded = new List<(PortfolioRun Run, long? RowVersion)>();
            foreach (var trading in facts.TradingAccounts.OrderBy(item => item.PortfolioId).ThenBy(item => item.Currency, StringComparer.Ordinal))
            {
                if (!isTradingOn || !sources.TryGetValue(trading.AccountId, out var source))
                {
                    continue;
                }

                var (phase, day) = schedule.PhaseOf(source, now);
                var last = runs.GetValueOrDefault((trading.PortfolioId, trading.Currency));
                if (phase == TradingSchedule.Phase.Closed || last?.TradingDay == day)
                {
                    continue;
                }

                var due = facts.Allocations.Where(allocation => allocation.PortfolioId == trading.PortfolioId && allocation.Currency == trading.Currency && allocation.Unplaced > 0m).ToArray();
                var run = new PortfolioRun { PortfolioId = trading.PortfolioId, Currency = trading.Currency, TradingDay = day, Time = now };
                if (phase == TradingSchedule.Phase.PastCutoff)
                {
                    if (due.Length > 0)
                    {
                        run.Outcome = PortfolioRunOutcome.Missed;
                        recorded.Add((run, last?.RowVersion));
                    }

                    continue;
                }

                // Every holding it targets must have a price, whatever its time: without one its shares can't be figured.  A
                // portfolio that targets nothing yet (no weights, no ranking) isn't ready to decide.
                var targets = facts.Targets.FirstOrDefault(set => set.PortfolioId == trading.PortfolioId && set.Currency == trading.Currency)?.Targets.Where(target => target.Fraction > 0m).ToArray() ?? [];
                if (targets.Length == 0 || targets.Any(target => !priced.Contains((trading.PortfolioId, trading.Currency, target.AssetId))))
                {
                    continue;
                }

                run.Outcome = PortfolioRunOutcome.Decided;
                recorded.Add((run, last?.RowVersion));

                // Sent in this order, and a broker fills purchases in the order they arrive: sales first, whose proceeds pay for the
                // purchases; then purchases from the largest to the smallest in money, so if the market moves more than the band and
                // the cash runs short, only the smallest are refused, and the band takes them up later (founder, December 17).
                var groups = due.GroupBy(allocation => new OrderKey(allocation.AccountId, allocation.AssetId, allocation.Side))
                    .OrderBy(group => group.Key.AccountId)
                    .ThenBy(group => group.Key.Side == OrderSide.Sell ? 0 : 1)
                    .ThenByDescending(group => group.Sum(allocation => allocation.Unplaced) * group.First().Unit)
                    .ThenBy(group => group.Key.AssetId);
                foreach (var group in groups)
                {
                    var orderId = group.Key.OrderIdOn(day);
                    if (orders.ContainsKey(orderId))
                    {
                        continue;
                    }

                    var first = group.First();
                    inserted.Add(new RunDecision(
                        new TradeAllocation
                        {
                            TradeAllocationId = IdOf(trading.PortfolioId, group.Key, day),
                            PortfolioId = trading.PortfolioId,
                            AccountId = group.Key.AccountId,
                            AssetId = group.Key.AssetId,
                            SettlementAssetId = first.SettlementAssetId,
                            Currency = trading.Currency,
                            Side = group.Key.Side,
                            TradingDay = day,
                            Quantity = group.Sum(allocation => allocation.Unplaced),
                            Filled = 0m,
                            Price = first.Unit,
                            Status = TradeAllocationStatus.Open,
                            OrderId = orderId,
                        },
                        group.Key));
                }
            }

            return new RunChanges(inserted, updated, deleted, recorded);
        }

        /// <summary>Writes the changes in the cycle's transaction: the runs, the stored allocations, and the orders they are sent as.</summary>
        /// <param name="transaction">The cycle's transaction.</param>
        /// <param name="changes">The changes.</param>
        /// <param name="now">The time.</param>
        public static void Write(LedgerTransaction transaction, RunChanges changes, DateTimeOffset now)
        {
            ArgumentNullException.ThrowIfNull(changes);
            foreach (var (id, rowVersion) in changes.Deleted)
            {
                transaction.DeleteTradeAllocation(id, rowVersion);
            }

            foreach (var row in changes.Updated)
            {
                transaction.UpdateTradeAllocation(row);
            }

            foreach (var (run, rowVersion) in changes.Runs)
            {
                if (rowVersion is { } version)
                {
                    run.RowVersion = version;
                    transaction.UpdatePortfolioRun(run);
                }
                else
                {
                    transaction.InsertPortfolioRun(run);
                }
            }

            foreach (var decided in changes.Inserted)
            {
                transaction.InsertTradeAllocation(decided.Allocation);
                OrderRule.Write(transaction, decided.Key, decided.Allocation.OrderId, decided.Allocation.Quantity, decided.Allocation.Price, now);
            }
        }

        private static TradeAllocation RowOf(TradeAllocationFact fact) => new()
        {
            TradeAllocationId = fact.TradeAllocationId,
            PortfolioId = fact.PortfolioId,
            AccountId = fact.AccountId,
            AssetId = fact.AssetId,
            SettlementAssetId = fact.SettlementAssetId,
            Currency = fact.Currency,
            Side = fact.Side,
            TradingDay = fact.TradingDay,
            Quantity = fact.Quantity,
            Filled = fact.Filled,
            Price = fact.Price,
            Status = fact.Status,
            OrderId = fact.OrderId,
            RowVersion = fact.RowVersion,
        };
    }
}
