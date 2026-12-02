// <copyright file="Thermostat.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// The thermostat (pre-registration §20): the share of a portfolio invested so its mix runs at the volatility target,
    /// the target over the mix's measured volatility (annualized sample standard deviation of its last 21 daily total
    /// returns), at most all of it.  The rest is cash.  One function for the ledger, which trades it, and the preview.
    /// </summary>
    public static class Thermostat
    {
        /// <summary>The daily returns in the measure: the Joe 10's.</summary>
        public const int DefaultWindow = 21;

        /// <summary>The annualized sample standard deviation of daily returns.</summary>
        /// <param name="returns">The daily returns.</param>
        /// <returns>The volatility; NaN with fewer than two.</returns>
        public static double VolatilityOf(IReadOnlyList<double> returns)
        {
            ArgumentNullException.ThrowIfNull(returns);
            return returns.Count < 2 ? double.NaN : Performance.StandardDeviation(returns) * Math.Sqrt(Performance.MarketDaysAYear);
        }

        /// <summary>The share invested for a target and a measured volatility: target ÷ volatility, at most one.</summary>
        /// <param name="target">The volatility target (0.15 for 15%).</param>
        /// <param name="volatility">The measured volatility.</param>
        /// <returns>The share, rounded down to six places; one when no movement was measured.</returns>
        public static decimal ShareFor(decimal target, double volatility) =>
            !double.IsFinite(volatility) || volatility <= 0d ? 1m : Math.Min(1m, Math.Round(target / (decimal)volatility, 6, MidpointRounding.ToZero));

        /// <summary>The mix's daily returns: its holdings' returns weighted by their fractions (normalized), on the days all have one.</summary>
        /// <param name="mix">Each holding's returns and fraction.</param>
        /// <returns>The mix's returns, oldest first.</returns>
        public static IReadOnlyList<(DateOnly Date, double Return)> MixReturns(IReadOnlyList<(IReadOnlyDictionary<DateOnly, double> Returns, decimal Fraction)> mix)
        {
            ArgumentNullException.ThrowIfNull(mix);
            if (mix.Count == 0)
            {
                return [];
            }

            var total = mix.Sum(item => item.Fraction);
            var days = mix.Skip(1).Aggregate((IEnumerable<DateOnly>)mix[0].Returns.Keys, (common, item) => common.Intersect(item.Returns.Keys)).Order().ToArray();
            return days.Select(day => (day, mix.Sum(item => (double)(item.Fraction / total) * item.Returns[day]))).ToArray();
        }
    }
}
