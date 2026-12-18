// <copyright file="IndexWeights.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// A personal index's members and weights from a ranking (the published rule of the Joe 20 by Size at 18%): the first N companies
    /// in rank order that aren't restricted, the next company taking a restricted one's place, each weighted by its full
    /// market value at the rebalance's close, the ranking day's value grown by its total return from the ranking's close to
    /// the rebalance's.  One function for the ledger, which trades it, and the page, which shows what it would have done.
    /// </summary>
    public static class IndexWeights
    {
        /// <summary>The members a ranking gives an index of a size, and the restricted companies passed over on the way.</summary>
        /// <typeparam name="T">The ranked company.</typeparam>
        /// <param name="ranked">The ranking's companies, in rank order.</param>
        /// <param name="companies">How many companies the index holds.</param>
        /// <param name="isRestricted">Whether a company is restricted for the portfolio.</param>
        /// <returns>The members, from the largest, and the restricted companies passed over.</returns>
        public static (IReadOnlyList<T> Members, IReadOnlyList<T> PassedOver) Choose<T>(IEnumerable<T> ranked, int companies, Func<T, bool> isRestricted)
        {
            ArgumentNullException.ThrowIfNull(ranked);
            ArgumentNullException.ThrowIfNull(isRestricted);
            var chosen = new List<T>();
            var passed = new List<T>();
            foreach (var company in ranked)
            {
                if (chosen.Count >= companies)
                {
                    break;
                }

                (isRestricted(company) ? passed : chosen).Add(company);
            }

            return (chosen, passed);
        }

        /// <summary>The members' weights: each one's value over the members' total.</summary>
        /// <typeparam name="T">The member.</typeparam>
        /// <param name="members">The members.</param>
        /// <param name="value">Each member's value at the rebalance.</param>
        /// <returns>Each member with its weight; none when the total isn't positive.</returns>
        public static IReadOnlyList<(T Member, decimal Weight)> Weigh<T>(IReadOnlyList<T> members, Func<T, decimal> value)
        {
            ArgumentNullException.ThrowIfNull(members);
            ArgumentNullException.ThrowIfNull(value);
            var total = members.Sum(value);
            return total > 0m ? [.. members.Select(member => (member, value(member) / total))] : [];
        }

        /// <summary>A company's growth from one close to a later one: the product of its daily total returns after the first through the second.</summary>
        /// <param name="returns">Its daily total returns, by day.</param>
        /// <param name="after">The first close (its own return is not counted).</param>
        /// <param name="through">The last close.</param>
        /// <returns>The growth (1 when there are no returns in between).</returns>
        public static decimal Growth(IReadOnlyDictionary<DateOnly, double> returns, DateOnly after, DateOnly through)
        {
            ArgumentNullException.ThrowIfNull(returns);
            var growth = 1.0;
            foreach (var (day, value) in returns)
            {
                if (day > after && day <= through)
                {
                    growth *= 1 + value;
                }
            }

            return (decimal)growth;
        }
    }
}
