// <copyright file="RunDueRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Linq;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>Derives when a portfolio's run is due (<see cref="RunDue"/>).</summary>
    [Name("Trading.RunDue")]
    public sealed class RunDueRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            PrimaryBroker primary = default!;
            TradingWindowFact window = default!;

            this.When()
                .Match(() => primary)
                .Match(() => window, candidate => candidate.OpenBrokers.Contains(primary.Source))
                .Not<PortfolioRunFact>(run => run.PortfolioId == primary.PortfolioId, run => run.Currency == primary.SettlementCurrency, run => run.TradingDay == window.TradingDay);

            this.Then()
                .Yield(_ => new RunDue(primary.PortfolioId, primary.SettlementCurrency, window.TradingDay, window.QuotesSince));
        }
    }
}
