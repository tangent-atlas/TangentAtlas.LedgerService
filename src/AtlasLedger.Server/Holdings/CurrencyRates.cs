// <copyright file="CurrencyRates.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// Exchange rates, for showing values in a base currency (<c>currency-design.md</c>, <c>model-rules.md</c>).  Rates are
    /// data: used as published, never inverted or chained, and never in trading.  An account has no currency: nothing here
    /// says what currency an account is in.
    /// </summary>
    public static class CurrencyRates
    {
        /// <summary>The published rates, by (from, to) currency.</summary>
        /// <param name="rates">The rates.</param>
        /// <returns>The table.</returns>
        public static IReadOnlyDictionary<(string From, string To), decimal> Table(IEnumerable<CurrencyRate> rates) =>
            rates.ToDictionary(rate => (rate.FromCurrency, rate.ToCurrency), rate => rate.Rate);

        /// <summary>
        /// The rate from one currency to another: 1 for a currency in itself, else as published (0 between Play Money and real
        /// money); null when none is published.
        /// </summary>
        /// <param name="from">The currency converted from.</param>
        /// <param name="to">The currency converted to.</param>
        /// <param name="rates">The published rates.</param>
        /// <returns>The rate, or null.</returns>
        public static decimal? Rate(string from, string to, IReadOnlyDictionary<(string From, string To), decimal> rates)
        {
            ArgumentNullException.ThrowIfNull(rates);
            return string.Equals(from, to, StringComparison.Ordinal) ? 1m : rates.TryGetValue((from, to), out var rate) ? rate : null;
        }

        /// <summary>
        /// The rate history can be converted at until daily rates are loaded: 1 or 0, which never change; null for any other
        /// rate (history at today's rate would leave the currency's moves out of the return), or none.
        /// </summary>
        /// <param name="from">The currency converted from.</param>
        /// <param name="to">The currency converted to.</param>
        /// <param name="rates">The published rates.</param>
        /// <returns>1, 0, or null.</returns>
        public static decimal? HistoryRate(string from, string to, IReadOnlyDictionary<(string From, string To), decimal> rates) =>
            Rate(from, to, rates) is { } rate && (rate == 1m || rate == 0m) ? rate : null;
    }
}
