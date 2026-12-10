// <copyright file="VolatilityUnreachableBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>No blend of stocks and the reserve meets the volatility target.</summary>
    [Name("Breach.VolatilityTargetUnreachable")]
    public sealed class VolatilityUnreachableBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            InvestedShare share = default!;
            this.When()
                .Match(() => share, candidate => candidate.IsUnreachable);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.VolatilityTargetUnreachable, share.Currency), share.PortfolioId, AlertSeverity.Warning, "Its volatility target can't be met.", share.Reason));
        }
    }
}
