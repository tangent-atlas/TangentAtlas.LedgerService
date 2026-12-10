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
    /// returns), at most all of it.  The rest is the reserve asset.  One function for the ledger, which trades it, and the preview.
    /// </summary>
    public static class Thermostat
    {
        /// <summary>The daily returns in the measure: the Joe 10's.</summary>
        public const int DefaultWindow = 21;

        /// <summary>
        /// The thermostat's band (§20, founder December 5): every holding is traded to the new share only when it differs from
        /// the share in stocks by more than two points.
        /// </summary>
        public const decimal ShareBand = 0.02m;

        /// <summary>The holdings' band (§20): inside the thermostat's band, a holding is traded back to its weight only when it is more than 0.5% of the portfolio off it.</summary>
        public const decimal WeightBand = 0.005m;

        /// <summary>The SEC fee on sales in the backtests and the forward test: 0.21 basis points.</summary>
        public const decimal SaleFee = 0.000021m;

        /// <summary>
        /// §20's decision at a close: past the band, the measured share, and every holding traded to it; otherwise the share
        /// in stocks is left where it drifted.
        /// </summary>
        /// <param name="measured">The share the thermostat measured.</param>
        /// <param name="current">The share in stocks now.</param>
        /// <returns>The share the holdings' targets use, and whether every holding is traded to it.</returns>
        public static (double Share, bool TradeAll) Settle(double measured, double current) =>
            Math.Abs(measured - current) > (double)ShareBand ? (measured, true) : (current, false);

        /// <summary>§20's decision at a close, in the ledger's decimals (<see cref="Settle(double, double)"/>).</summary>
        /// <param name="measured">The share the thermostat measured.</param>
        /// <param name="current">The share in stocks now.</param>
        /// <returns>The share the holdings' targets use, and whether every holding is traded to it.</returns>
        public static (decimal Share, bool TradeAll) Settle(decimal measured, decimal current) =>
            Math.Abs(measured - current) > ShareBand ? (measured, true) : (current, false);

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
        /// <returns>The share, rounded down to six places: zero for a target of zero (all in the reserve, whatever was measured); otherwise one when no movement was measured.</returns>
        public static decimal ShareFor(decimal target, double volatility) =>
            target <= 0m ? 0m : !double.IsFinite(volatility) || volatility <= 0d ? 1m : Math.Min(1m, Math.Round(target / (decimal)volatility, 6, MidpointRounding.ToZero));

        /// <summary>
        /// The share in stocks when the rest is a reserve asset that moves too (founder, December 5 and 7, 2026): the largest
        /// share whose blend of stocks and reserve runs at or under the target.  The blend's volatility is that of
        /// s × stocks + (1 − s) × reserve: s²a² + 2s(1 − s)ρab + (1 − s)²b², for the stocks' volatility a, the reserve's b and
        /// their correlation ρ.  With a reserve that doesn't move (cash) this is <see cref="ShareFor(decimal, double)"/>.
        /// </summary>
        /// <param name="target">The volatility target (0.15 for 15%).</param>
        /// <param name="stocks">The stocks' measured volatility.</param>
        /// <param name="reserve">The reserve asset's measured volatility (0 for cash).</param>
        /// <param name="correlation">How the two moved together, from −1 to 1 (ignored for cash).</param>
        /// <returns>The share, rounded down to six places: zero for a target of zero (all in the reserve, whatever was
        /// measured); null when no share keeps the blend at or under the target.</returns>
        public static decimal? ShareFor(decimal target, double stocks, double reserve, double correlation)
        {
            if (target <= 0m)
            {
                return 0m;
            }

            if (!double.IsFinite(reserve) || reserve <= 0d)
            {
                return ShareFor(target, stocks);
            }

            var limit = (double)target * (double)target;
            var a = double.IsFinite(stocks) && stocks > 0d ? stocks : 0d;
            var b = reserve;
            var rho = double.IsFinite(correlation) ? Math.Clamp(correlation, -1d, 1d) : 0d;
            double Variance(double s) => (s * s * a * a) + (2d * s * (1d - s) * rho * a * b) + ((1d - s) * (1d - s) * b * b);
            if (Variance(1d) <= limit)
            {
                return 1m;
            }

            // The variance is a convex quadratic in s; above the target at s = 1, so the answer is its larger root, if any.
            var quadratic = (a * a) - (2d * rho * a * b) + (b * b);
            var linear = (2d * rho * a * b) - (2d * b * b);
            var constant = (b * b) - limit;
            double root;
            if (quadratic <= 1e-18)
            {
                if (Math.Abs(linear) <= 1e-18)
                {
                    return null;
                }

                root = -constant / linear;
            }
            else
            {
                var discriminant = (linear * linear) - (4d * quadratic * constant);
                if (discriminant < 0d)
                {
                    return null;
                }

                root = (-linear + Math.Sqrt(discriminant)) / (2d * quadratic);
            }

            if (!double.IsFinite(root) || root < 0d || Variance(Math.Max(0d, root)) > limit * (1d + 1e-9))
            {
                return null;
            }

            return Math.Clamp(Math.Round((decimal)root, 6, MidpointRounding.ToZero), 0m, 1m);
        }

        /// <summary>The sample correlation of two series of daily returns, paired day by day.</summary>
        /// <param name="first">The first series.</param>
        /// <param name="second">The second, as long as the first.</param>
        /// <returns>The correlation; NaN with fewer than two pairs, or when either series doesn't move.</returns>
        public static double CorrelationOf(IReadOnlyList<double> first, IReadOnlyList<double> second)
        {
            ArgumentNullException.ThrowIfNull(first);
            ArgumentNullException.ThrowIfNull(second);
            var count = Math.Min(first.Count, second.Count);
            if (count < 2)
            {
                return double.NaN;
            }

            double meanFirst = 0d, meanSecond = 0d;
            for (var i = 0; i < count; i++)
            {
                meanFirst += first[i];
                meanSecond += second[i];
            }

            meanFirst /= count;
            meanSecond /= count;
            double covariance = 0d, varianceFirst = 0d, varianceSecond = 0d;
            for (var i = 0; i < count; i++)
            {
                var x = first[i] - meanFirst;
                var y = second[i] - meanSecond;
                covariance += x * y;
                varianceFirst += x * x;
                varianceSecond += y * y;
            }

            return varianceFirst <= 0d || varianceSecond <= 0d ? double.NaN : covariance / Math.Sqrt(varianceFirst * varianceSecond);
        }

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
