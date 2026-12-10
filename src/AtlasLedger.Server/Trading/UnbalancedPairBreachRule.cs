// <copyright file="UnbalancedPairBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>A pair's legs don't sum to zero: the invariant failed.</summary>
    [Name("Breach.UnbalancedPair")]
    public sealed class UnbalancedPairBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            Allocation allocation = default!;
            this.When()
                .Match(() => allocation, candidate => candidate.Value + candidate.SettlementValue != 0m);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.UnbalancedPair, allocation.AllocationId), allocation.PortfolioId, AlertSeverity.Error, "An allocation isn't balanced.", "An allocation's two legs don't sum to zero."));
        }
    }
}
