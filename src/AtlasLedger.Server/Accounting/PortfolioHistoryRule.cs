// <copyright file="PortfolioHistoryRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Accounting
{
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;
    using CurrencyRate = AtlasLedger.Server.Holdings.CurrencyRate;

    /// <summary>
    /// Each portfolio's history and statistics (<see cref="PortfolioBooks"/>) in each currency it can be shown in (its base
    /// currency and every currency its accounts are measured in), recomputed whenever an account's history, the tree, a move or
    /// a rate changes (about once a day); live ticks don't touch it.
    /// </summary>
    [Name("Accounting.PortfolioHistory")]
    public sealed class PortfolioHistoryRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioFact portfolio = default!;
            IEnumerable<EdgeFact> edges = default!;
            IEnumerable<NodeMovedEvent> moves = default!;
            IEnumerable<AccountFact> accounts = default!;
            IEnumerable<AccountHistorySet> histories = default!;
            IEnumerable<CurrencyRate> rates = default!;
            this.When()
                .Match(() => portfolio)
                .Query(() => edges, query => query.Match<EdgeFact>().Collect())
                .Query(() => moves, query => query.Match<NodeMovedEvent>().Collect())
                .Query(() => accounts, query => query.Match<AccountFact>().Collect())
                .Query(() => histories, query => query.Match<AccountHistorySet>().Collect())
                .Query(() => rates, query => query.Match<CurrencyRate>().Collect());
            this.Then()
                .Yield(_ => PortfolioBooks.BuildAll(
                    portfolio.PortfolioId,
                    new TreeOverTime(edges, moves),
                    accounts.ToArray(),
                    histories.SelectMany(set => set.Histories).ToArray(),
                    CurrencyRates.Table(rates),
                    string.IsNullOrEmpty(portfolio.BaseCurrency) ? CurrencyCode.UnitedStatesDollar : portfolio.BaseCurrency));
        }
    }
}
