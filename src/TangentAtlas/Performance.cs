// <copyright file="Performance.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>The performance formulas.</summary>
    public static class Performance
    {
        /// <summary>The market days in a year, for daily rates and annualizing.</summary>
        public const int MarketDaysAYear = 252;

        /// <summary>
        /// Measures daily returns.
        /// </summary>
        /// <param name="returns">The daily returns.</param>
        /// <param name="riskFree">Each day's risk-free return, the same length (0 where there is none).</param>
        /// <returns>The figures; each null where it can't be measured.</returns>
        public static PerformanceFigures Measure(IReadOnlyList<double> returns, IReadOnlyList<double> riskFree)
        {
            ArgumentNullException.ThrowIfNull(returns);
            ArgumentNullException.ThrowIfNull(riskFree);
            var excess = returns.Select((value, index) => value - riskFree[index]).ToArray();
            var annual = Math.Sqrt(MarketDaysAYear);
            double? total = returns.Count > 0 ? returns.Aggregate(1d, (product, item) => product * (1d + item)) - 1d : null;
            double? annualized = total is { } compounded && compounded > -1d ? Math.Pow(1d + compounded, (double)MarketDaysAYear / returns.Count) - 1d : null;
            double? volatility = returns.Count > 1 ? StandardDeviation(returns) * annual : null;
            var excessDeviation = excess.Length > 1 ? StandardDeviation(excess) : 0d;

            // Undefined when the portfolio itself doesn't move (all in cash): the risk-free rate's day-to-day wobble alone would
            // divide by almost nothing (a portfolio of Play Money showed −9,710).  A volatility that rounds to zero is none.
            double? sharpe = excessDeviation > 0d && volatility is > 0.0000005d ? excess.Average() / excessDeviation * annual : null;
            double? drawdown = null;
            if (returns.Count > 0)
            {
                var level = 1d;
                var peak = 1d;
                var worst = 0d;
                foreach (var item in returns)
                {
                    level *= 1d + item;
                    peak = Math.Max(peak, level);
                    worst = Math.Max(worst, 1d - (level / peak));
                }

                drawdown = worst;
            }

            return new PerformanceFigures(returns.Count, Round(total), Round(annualized), Round(volatility), Round(sharpe), Round(drawdown));
        }

        /// <summary>The sample standard deviation.</summary>
        /// <param name="values">At least two values.</param>
        /// <returns>The standard deviation.</returns>
        public static double StandardDeviation(IReadOnlyList<double> values)
        {
            ArgumentNullException.ThrowIfNull(values);
            var mean = values.Average();
            return Math.Sqrt(values.Sum(value => (value - mean) * (value - mean)) / (values.Count - 1));
        }

        private static decimal? Round(double? value) => value is { } number && double.IsFinite(number) ? Math.Round((decimal)number, 6, MidpointRounding.ToEven) : null;
    }
}
