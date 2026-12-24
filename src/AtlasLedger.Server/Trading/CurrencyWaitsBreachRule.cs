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
    /// A security held in a traded currency has no market price at all, so the currency has no value and no
    /// shares can be figured in it.  An old price is a price: that is <see cref="StalePricesBreachRule"/>'s to say.
    /// </summary>
    [Name("Breach.CurrencyWaits")]
    public sealed class CurrencyWaitsBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            TradingAccount trading = default!;
            IEnumerable<PoolMember> members = default!;
            IEnumerable<PositionState> positions = default!;
            IEnumerable<EffectivePrice> prices = default!;
            IReadOnlyList<Guid> waiting = default!;
            this.When()
                .Match(() => trading)
                .Query(() => members, query => query.Match<PoolMember>(member => member.PortfolioId == trading.PortfolioId).Collect())
                .Query(() => positions, query => query.Match<PositionState>(position => position.QuoteCurrency == trading.Currency).Collect())
                .Query(() => prices, query => query.Match<EffectivePrice>(price => price.Currency == trading.Currency).Collect())
                .Let(() => waiting, () => PoolValueRule.WaitingOf(trading.Currency, members, positions, prices))
                .Having(() => waiting.Count > 0);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.CurrencyWaits, trading.Currency), trading.PortfolioId, AlertSeverity.Warning, $"Its {trading.Currency} holdings wait for prices.", $"{waiting.Count} holding(s) in {trading.Currency} have no market price; nothing in {trading.Currency} trades until they do."));
        }
    }
}
