// <copyright file="PoolValueRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// Values a pool in one of its traded currencies: everything its accounts hold in that currency, at the latest market
    /// prices, whatever their time: on a weekend, or after a restart, last night's close (founder, December 12).  Only while a
    /// security held in a tradable account has no market price at all does the currency wait, with no value.
    /// </summary>
    [Name("Trading.PoolValue")]
    public sealed class PoolValueRule : Rule
    {
        /// <summary>The securities held in a pool's tradable accounts in a currency that have no market price at all.</summary>
        /// <param name="currency">The currency.</param>
        /// <param name="members">The pool's accounts.</param>
        /// <param name="positions">The holdings in the currency.</param>
        /// <param name="prices">The prices in the currency.</param>
        /// <returns>The assets waiting for a price.</returns>
        public static IReadOnlyList<Guid> WaitingOf(string currency, IEnumerable<PoolMember> members, IEnumerable<PositionState> positions, IEnumerable<EffectivePrice> prices)
        {
            ArgumentNullException.ThrowIfNull(members);
            ArgumentNullException.ThrowIfNull(positions);
            ArgumentNullException.ThrowIfNull(prices);
            var tradable = members.Where(member => member.IsTradable).Select(member => member.AccountId).ToHashSet();
            var priced = prices.Where(price => price.Source == PriceSource.Market).Select(price => price.AssetId).ToHashSet();
            return positions
                .Where(position => position.QuoteCurrency == currency && position.Quantity != 0m && position.AssetType != AssetType.Cash && tradable.Contains(position.AccountId) && !priced.Contains(position.AssetId))
                .Select(position => position.AssetId)
                .Distinct()
                .Order()
                .ToArray();
        }

        /// <inheritdoc/>
        public override void Define()
        {
            TradingAccount trading = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<EffectivePrice> prices = default!;
            IEnumerable<PositionValue> values = default!;
            IReadOnlyList<Guid> waiting = default!;

            this.When()
                .Match(() => trading)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.QuoteCurrency == trading.Currency).Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>(price => price.Currency == trading.Currency).Collect())
                .Query(() => values, query => query.Match<PositionValue>(value => value.Currency == trading.Currency).Collect())
                .Let(() => waiting, () => WaitingOf(trading.Currency, members, positions, prices))
                .Having(() => waiting.Count == 0);

            this.Then()
                .Yield(_ => new PoolValue(trading.PortfolioId, trading.Currency, values.Where(value => members.Any(member => member.AccountId == value.AccountId)).Sum(value => value.Value)));
        }
    }
}
