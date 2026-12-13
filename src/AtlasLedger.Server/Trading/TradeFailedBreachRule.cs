// <copyright file="TradeFailedBreachRule.cs" company="Tangent Atlas">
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
    /// A trade the run decided ended without filling all of it: rejected, cancelled, expired, or the rest of a partial fill
    /// (state-machine design §15).  An error on its account until the person or the operator clears it; until then its asset
    /// isn't traded again.
    /// </summary>
    [Name("Breach.TradeFailed")]
    public sealed class TradeFailedBreachRule : Rule
    {
        /// <summary>The breach for a failed trade.</summary>
        /// <param name="failed">The failed stored allocation.</param>
        /// <returns>The breach.</returns>
        public static Breach BreachOf(TradeAllocationFact failed)
        {
            System.ArgumentNullException.ThrowIfNull(failed);
            return new Breach(
                BreachRules.Named(BreachRules.TradeFailed, failed.TradeAllocationId),
                failed.AccountId,
                AlertSeverity.Error,
                "A trade didn't fill.",
                string.Create(CultureInfo.InvariantCulture, $"A {(failed.Side == OrderSide.Buy ? "purchase" : "sale")} of {failed.Quantity - failed.Filled:0.######} shares decided on {failed.TradingDay:MMMM d} didn't fill. It stays until it is cleared; until then the holding isn't traded again."));
        }

        /// <inheritdoc/>
        public override void Define()
        {
            TradeAllocationFact failed = default!;
            this.When()
                .Match(() => failed, candidate => candidate.Status == TradeAllocationStatus.Failed);
            this.Then()
                .Yield(_ => BreachOf(failed));
        }
    }
}
