// <copyright file="Reach.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// How much of its targets a pool's trading account can pay for.  Every account counts in the pool, but only one trades, and
    /// it can't spend cash another account holds: when the targets need more than it can reach, each is scaled by the same share,
    /// so the mix stays the model's and no purchase is sent that its broker would refuse.  The reserve asset gives way first,
    /// since it stands in for cash.
    /// </summary>
    /// <param name="PortfolioId">The governing portfolio.</param>
    /// <param name="Currency">The currency.</param>
    /// <param name="Share">The share of each target it can reach; 1 when it can reach them all.</param>
    /// <param name="Reserve">The most of the pool the reserve asset can take, as a fraction.</param>
    public sealed record Reach(Guid PortfolioId, string Currency, decimal Share, decimal Reserve)
    {
        /// <summary>The reach of a pool's trading account.</summary>
        /// <param name="targets">The pool's targets.</param>
        /// <param name="trading">The currency's trading account.</param>
        /// <param name="poolValue">The pool's value in the currency.</param>
        /// <param name="values">What the pool's accounts hold in the currency.</param>
        /// <param name="cash">The cash assets.</param>
        /// <returns>The reach.</returns>
        public static Reach Of(TargetSet targets, TradingAccount trading, decimal poolValue, IEnumerable<PositionValue> values, IReadOnlySet<Guid> cash)
        {
            ArgumentNullException.ThrowIfNull(targets);
            ArgumentNullException.ThrowIfNull(trading);
            ArgumentNullException.ThrowIfNull(values);
            ArgumentNullException.ThrowIfNull(cash);
            if (poolValue <= 0m)
            {
                return new Reach(targets.PortfolioId, targets.Currency, 1m, 1m);
            }

            // Out of reach: the other accounts' cash, and any security the model names without a weight, which is never traded.
            var held = values.ToArray();
            var targeted = targets.Targets.Select(target => target.AssetId).ToHashSet();
            var outOfReach = held.Where(value => cash.Contains(value.AssetId) ? value.AccountId != trading.AccountId : !targeted.Contains(value.AssetId)).Sum(value => value.Value);
            var reachable = Math.Max(0m, poolValue - outOfReach) / poolValue;

            // What the other accounts hold of a target stays there: it fills that much of the target, and pays for nothing else.
            var elsewhere = held.Where(value => value.AccountId != trading.AccountId).GroupBy(value => value.AssetId).ToDictionary(group => group.Key, group => Math.Max(0m, group.Sum(value => value.Value)) / poolValue);
            var reserve = targets.Targets.Where(target => target.IsReserve).Sum(target => elsewhere.GetValueOrDefault(target.AssetId));
            var open = targets.Targets.Where(target => !target.IsReserve).Select(target => (target.Fraction, Elsewhere: elsewhere.GetValueOrDefault(target.AssetId))).ToList();
            var left = reachable - reserve;
            var share = 1m;
            while (true)
            {
                // A target already filled elsewhere at this share leaves the scaling, which can only lower the share for the rest.
                var filled = open.Where(target => target.Fraction * share <= target.Elsewhere).ToArray();
                left -= filled.Sum(target => target.Elsewhere);
                open.RemoveAll(target => target.Fraction * share <= target.Elsewhere);
                var wanted = open.Sum(target => target.Fraction);
                if (wanted * share <= left)
                {
                    return new Reach(targets.PortfolioId, targets.Currency, share, reserve + left - (wanted * share));
                }

                if (left <= 0m)
                {
                    return new Reach(targets.PortfolioId, targets.Currency, 0m, reserve);
                }

                share = left / wanted;
                if (!open.Any(target => target.Fraction * share <= target.Elsewhere))
                {
                    return new Reach(targets.PortfolioId, targets.Currency, share, reserve);
                }
            }
        }

        /// <summary>A target as far as the trading account can reach it.</summary>
        /// <param name="target">The target.</param>
        /// <param name="elsewhere">What the other accounts hold of it, as a fraction of the pool.</param>
        /// <returns>The target to trade to: never more than the model's, and never less than what is held elsewhere toward it.</returns>
        public TargetWeight Limit(TargetWeight target, decimal elsewhere)
        {
            ArgumentNullException.ThrowIfNull(target);
            var reached = target.IsReserve ? this.Reserve : Math.Max(target.Fraction * this.Share, elsewhere);
            return reached < target.Fraction ? target with { Fraction = Math.Max(0m, reached) } : target;
        }
    }
}
