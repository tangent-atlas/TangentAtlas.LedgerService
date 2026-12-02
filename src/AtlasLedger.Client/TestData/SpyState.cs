// <copyright file="SpyState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Client.TestData
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text.Json;

    /// <summary>
    /// SPY at a close, held under the Joe 10's thermostat: its closing price and the share of the account in it.
    /// </summary>
    /// <param name="Price">SPY's closing price.</param>
    /// <param name="StockShare">The share in SPY after the thermostat: the 15% target over SPY's volatility, at most all of
    /// it.</param>
    /// <param name="Volatility">SPY's volatility over the last 21 trading days (annualized), which set the share; null for the
    /// generic SPY.</param>
    public sealed record SpyState(decimal Price, decimal StockShare, decimal? Volatility)
    {
        /// <summary>The Joe 10's volatility target (pre-registration §20): the benchmark is held to the same.</summary>
        public const decimal Target = 0.15m;

        /// <summary>The trading days of returns in the volatility estimate, as the Joe 10's.</summary>
        public const int Window = 21;

        /// <summary>
        /// A generic SPY, for scripts that need no real data: $100 a share (where the simulated feed starts a ticker), half
        /// the account in it.
        /// </summary>
        /// <returns>The state.</returns>
        public static SpyState Generic() => new(100m, 0.5m, null);

        /// <summary>
        /// Reads SPY's daily closes, as EODHD's end-of-day API returns them (a JSON array of rows with <c>date</c>,
        /// <c>close</c> and <c>adjusted_close</c>), and sets the share in SPY at a close by the Joe 10's thermostat: the
        /// annualized sample standard deviation of the last 21 daily returns (from adjusted closes, so dividends don't count
        /// as drops), and the 15% target over it, at most one.
        /// </summary>
        /// <param name="path">The closes.</param>
        /// <param name="close">The trading date of the close (the Joe 10's).</param>
        /// <returns>The state.</returns>
        public static SpyState Read(string path, DateOnly close)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var rows = document.RootElement.EnumerateArray()
                .Select(row => (
                    Date: DateOnly.ParseExact(row.GetProperty("date").GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Close: row.GetProperty("close").GetDecimal(),
                    Adjusted: row.GetProperty("adjusted_close").GetDecimal()))
                .Where(row => row.Date <= close)
                .OrderBy(row => row.Date)
                .ToArray();
            if (rows.Length == 0 || rows[^1].Date != close)
            {
                throw new InvalidOperationException($"The closes have no row for {close:yyyy-MM-dd}.");
            }

            if (rows.Length < Window + 1)
            {
                throw new InvalidOperationException($"The closes have {rows.Length} rows up to {close:yyyy-MM-dd}; the thermostat needs {Window + 1}.");
            }

            var last = rows[^(Window + 1)..];
            var returns = last.Zip(last.Skip(1), (before, after) => (double)(after.Adjusted / before.Adjusted) - 1).ToArray();
            var volatility = (decimal)VolatilityOf(returns);
            return new SpyState(rows[^1].Close, Math.Min(1m, Target / volatility), volatility);
        }

        /// <summary>
        /// The annualized sample standard deviation of daily returns (252 trading days a year), as the forward test's.
        /// </summary>
        /// <param name="returns">The daily returns.</param>
        /// <returns>The volatility.</returns>
        public static double VolatilityOf(IReadOnlyList<double> returns)
        {
            ArgumentNullException.ThrowIfNull(returns);
            var mean = returns.Average();
            return Math.Sqrt(returns.Sum(value => (value - mean) * (value - mean)) / (returns.Count - 1)) * Math.Sqrt(252);
        }
    }
}
