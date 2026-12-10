// <copyright file="AllocationRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Trading
{
    using NRules.Fluent.Dsl;

    /// <summary>
    /// The allocation a balance calls for, a balanced pair with the settlement asset.  It exists exactly as long as the
    /// imbalance: when the asset reaches its target, the rule stops matching and the pair is retracted.
    /// </summary>
    [Name("Trading.Allocation")]
    public sealed class AllocationRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            Balance balance = default!;
            Allocation? allocation = default;

            this.When()
                .Match(() => balance)
                .Let(() => allocation, () => Balancing.AllocationOf(balance))
                .Having(() => allocation != null);

            this.Then()
                .Yield(_ => allocation!);
        }
    }
}
