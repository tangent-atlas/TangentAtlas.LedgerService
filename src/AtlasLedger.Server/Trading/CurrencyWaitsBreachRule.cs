// <copyright file="CurrencyWaitsBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System;
    using System.Collections.Generic;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;
    using EffectivePrice = AtlasLedger.Server.Holdings.EffectivePrice;

    /// <summary>
    /// A security held in a traded currency has no market price at all, so the currency has no value; or, while the trading
    /// window is open, has no quote from the market day, so nothing in the currency trades.  Outside the window an older price
    /// (last night's close on a weekend, or before the first quote) is the latest price, and nothing is wrong.
    /// </summary>
    [Name("Breach.CurrencyWaits")]
    public sealed class CurrencyWaitsBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            TradingAccount trading = default!;
            TradingWindowFact window = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<EffectivePrice> prices = default!;
            IReadOnlyList<Guid> none = default!;
            IReadOnlyList<Guid> waiting = default!;
            this.When()
                .Match(() => trading)
                .Match(() => window)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.QuoteCurrency == trading.Currency).Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>(price => price.Currency == trading.Currency).Collect())
                .Let(() => none, () => PoolValueRule.WaitingOf(trading.Currency, members, positions, prices))
                .Let(() => waiting, () => Waiting(none, window, trading.Currency, members, positions, prices))
                .Having(() => waiting.Count > 0);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.CurrencyWaits, trading.Currency), trading.PortfolioId, AlertSeverity.Warning, $"Its {trading.Currency} holdings wait for prices.", Detail(trading.Currency, none.Count > 0, waiting.Count)));
        }

        private static IReadOnlyList<Guid> Waiting(IReadOnlyList<Guid> none, TradingWindowFact window, string currency, IEnumerable<PoolMember> members, IEnumerable<PositionState> positions, IEnumerable<EffectivePrice> prices) =>
            none.Count > 0 ? none : window.IsOpen ? PoolValueRule.StaleOf(currency, members, positions, prices, window.TradingDay) : [];

        private static string Detail(string currency, bool unpriced, int count) => unpriced
            ? $"{count} holding(s) in {currency} have no market price; nothing in {currency} trades until they do."
            : $"{count} holding(s) in {currency} have no quote from today; nothing in {currency} trades until they do.";
    }
}
