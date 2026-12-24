// <copyright file="StalePricesBreachRule.cs" company="Tangent Atlas">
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
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// The market has moved on and the prices shares are figured from haven't.  One alert for the household, however many
    /// portfolios and securities it touches, and only a warning (founder, December 24: say when the system is unhealthy, and
    /// make no decision about shares or trades because of it).  Its words never change while it lasts, so it is one record.
    /// </summary>
    [Name("Breach.StalePrices")]
    public sealed class StalePricesBreachRule : Rule
    {
        /// <summary>Whether any price that shares are figured from is stale: of a security a trading portfolio holds or targets.</summary>
        /// <param name="since">The time a price is from, or later, unless it is stale.</param>
        /// <param name="tradings">The accounts that trade.</param>
        /// <param name="members">The pools' accounts.</param>
        /// <param name="positions">The holdings.</param>
        /// <param name="targets">The pools' targets.</param>
        /// <param name="prices">The market prices.</param>
        /// <returns>True when one is.  A security with no price at all isn't stale: its currency waits (<see cref="CurrencyWaitsBreachRule"/>).</returns>
        public static bool IsStale(DateTimeOffset since, IEnumerable<TradingAccount> tradings, IEnumerable<PoolMember> members, IEnumerable<PositionState> positions, IEnumerable<TargetSet> targets, IEnumerable<EffectivePrice> prices)
        {
            ArgumentNullException.ThrowIfNull(prices);
            var stale = prices.Where(price => price.AsOf < since).Select(price => price.AssetId).ToHashSet();
            if (stale.Count == 0)
            {
                return false;
            }

            var pools = tradings.Select(trading => (trading.PortfolioId, trading.Currency)).ToHashSet();
            var books = members.Where(member => member.IsTradable).SelectMany(member => pools.Where(pool => pool.PortfolioId == member.PortfolioId).Select(pool => (member.AccountId, pool.Currency))).ToHashSet();
            return positions.Any(position => position.Quantity != 0m && stale.Contains(position.AssetId) && books.Contains((position.AccountId, position.QuoteCurrency)))
                || targets.Where(set => pools.Contains((set.PortfolioId, set.Currency))).SelectMany(set => set.Targets).Any(target => target.Fraction > 0m && stale.Contains(target.AssetId));
        }

        /// <inheritdoc/>
        public override void Define()
        {
            NodeFact household = default!;
            PriceClockFact clock = default!;
            IEnumerable<TradingAccount> tradings = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<TargetSet> targets = default!;
            IEnumerable<EffectivePrice> prices = default!;
            this.When()
                .Match(() => household, candidate => candidate.NodeType == NodeType.Household, candidate => candidate.NodeStatus == NodeStatus.Active)
                .Match(() => clock)
                .Query(() => tradings, query => query.Match<TradingAccount>().Collect())
                .Query(() => members, query => query.Match<PoolMember>().Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.AssetType != AssetType.Cash).Collect())
                .Query(() => targets, query => query.Match<TargetSet>().Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>(price => price.Source == PriceSource.Market).Collect())
                .Having(() => IsStale(clock.Since, tradings, members, positions, targets, prices));
            this.Then()
                .Yield(_ => new Breach(BreachRules.StalePrices, household.NodeId, AlertSeverity.Warning, "Prices are stale.", "Some prices are more than 30 minutes behind the market. Shares are figured, and trades are made, at the latest prices there are. This clears by itself when prices update."));
        }
    }
}
