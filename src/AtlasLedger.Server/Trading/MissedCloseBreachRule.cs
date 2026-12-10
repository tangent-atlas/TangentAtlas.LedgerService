// <copyright file="MissedCloseBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using System.Globalization;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// A portfolio out of balance didn't trade at a close: its broker's cutoff passed with nothing decided, a price that
    /// never came or the server down through it (state-machine design §15).  A warning on the portfolio until its next run.
    /// </summary>
    [Name("Breach.MissedClose")]
    public sealed class MissedCloseBreachRule : Rule
    {
        /// <summary>The breach for a missed close.</summary>
        /// <param name="run">The portfolio's run, missed.</param>
        /// <returns>The breach.</returns>
        public static Breach BreachOf(PortfolioRunFact run)
        {
            System.ArgumentNullException.ThrowIfNull(run);
            return new Breach(
                BreachRules.Named(BreachRules.MissedClose, run.Currency),
                run.PortfolioId,
                AlertSeverity.Warning,
                string.Create(CultureInfo.InvariantCulture, $"Didn't trade at the close on {run.TradingDay:MMMM d}."),
                string.Create(CultureInfo.InvariantCulture, $"Its {run.Currency} holdings were out of balance and nothing was decided before the broker's cutoff. The next run trades normally."));
        }

        /// <inheritdoc/>
        public override void Define()
        {
            PortfolioRunFact run = default!;
            this.When()
                .Match(() => run, candidate => candidate.Outcome == PortfolioRunOutcome.Missed);
            this.Then()
                .Yield(_ => BreachOf(run));
        }
    }
}
