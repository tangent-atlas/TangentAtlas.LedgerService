// <copyright file="BreachRules.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Globalization;

    /// <summary>
    /// The kinds of breach (state-machine design §9).  Each is a derived fact, true while its condition holds; the cycle
    /// reconciles them with the stored alerts.  A kind with a second subject (a currency, an asset, an order) carries it in
    /// the rule's name, so each subject is its own record.
    /// </summary>
    public static class BreachRules
    {
        /// <summary>A currency of a pool waits for prices.</summary>
        public const string CurrencyWaits = "CurrencyWaits";

        /// <summary>The household's prices have stopped moving while the market's have.</summary>
        public const string StalePrices = "StalePrices";

        /// <summary>Several tradable accounts and none named.</summary>
        public const string NoPrimaryBroker = "NoPrimaryBroker";

        /// <summary>The model names a currency the primary broker holds nothing in.</summary>
        public const string CurrencyNotAtPrimaryBroker = "CurrencyNotAtPrimaryBroker";

        /// <summary>The reserve asset can't be used.</summary>
        public const string ReserveNotWorkable = "ReserveNotWorkable";

        /// <summary>No blend of stocks and reserve meets the volatility target.</summary>
        public const string VolatilityTargetUnreachable = "VolatilityTargetUnreachable";

        /// <summary>The trading account can't sell what the target needs.</summary>
        public const string TargetUnreachable = "TargetUnreachable";

        /// <summary>A restricted company is held in the pool.</summary>
        public const string RestrictedHolding = "RestrictedHolding";

        /// <summary>An index company's ticker already names another asset.</summary>
        public const string ListingTaken = "ListingTaken";

        /// <summary>A trade the run decided ended without filling all of it, and waits to be cleared.</summary>
        public const string TradeFailed = "TradeFailed";

        /// <summary>A portfolio out of balance didn't trade at a close: its broker's cutoff passed with nothing decided.</summary>
        public const string MissedClose = "MissedClose";

        /// <summary>A pair's legs don't sum to zero.</summary>
        public const string UnbalancedPair = "UnbalancedPair";

        /// <summary>An account's positions or cash at its broker differ from what the log adds up to (the daily comparison).</summary>
        public const string BrokerDisagrees = "BrokerDisagrees";

        /// <summary>A broker's record names a security the household doesn't know: the record waits.</summary>
        public const string BrokerSecurityUnknown = "BrokerSecurityUnknown";

        /// <summary>An account's broker hasn't answered for quotes for a while: its prices aren't moving.</summary>
        public const string BrokerUnreachable = "BrokerUnreachable";

        /// <summary>A rule's name with its second subject.</summary>
        /// <param name="kind">The kind.</param>
        /// <param name="subject">The second subject.</param>
        /// <returns>The name.</returns>
        public static string Named(string kind, string subject) => $"{kind} {subject}";

        /// <summary>A rule's name with an asset, order or other key as its second subject.</summary>
        /// <param name="kind">The kind.</param>
        /// <param name="subject">The key.</param>
        /// <returns>The name.</returns>
        public static string Named(string kind, Guid subject) => $"{kind} {subject:N}";

        /// <summary>A percentage, for the particulars.</summary>
        /// <param name="value">A fraction.</param>
        /// <returns>The text.</returns>
        public static string Percent(decimal value) => string.Create(CultureInfo.InvariantCulture, $"{value * 100m:0.##}%");

        /// <summary>A quantity, for the particulars.</summary>
        /// <param name="value">The quantity.</param>
        /// <returns>The text.</returns>
        public static string Shares(decimal value) => value.ToString("#,0.####", CultureInfo.InvariantCulture);
    }
}
