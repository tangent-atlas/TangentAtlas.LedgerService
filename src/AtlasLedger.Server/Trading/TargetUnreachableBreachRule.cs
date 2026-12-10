// <copyright file="TargetUnreachableBreachRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>The trading account can't sell what a target needs: the rest is held where the model doesn't trade.</summary>
    [Name("Breach.TargetUnreachable")]
    public sealed class TargetUnreachableBreachRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            Balance balance = default!;
            this.When()
                .Match(() => balance, candidate => candidate.Unreachable > 0m);
            this.Then()
                .Yield(_ => new Breach(BreachRules.Named(BreachRules.TargetUnreachable, balance.AssetId), balance.PortfolioId, AlertSeverity.Warning, "A target can't be reached.", $"Its target needs {BreachRules.Shares(balance.Unreachable)} more shares sold than its trading account holds; the rest is held in accounts the model doesn't trade."));
        }
    }
}
