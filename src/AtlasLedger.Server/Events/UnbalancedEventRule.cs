// <copyright file="UnbalancedEventRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An exchange within the books (a trade) that doesn't balance is a problem: a bug in whatever wrote it.
    /// </summary>
    [Name("Events.Unbalanced")]
    public sealed class UnbalancedEventRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountActivityEvent activity = default!;
            this.When()
                .Match(() => activity, candidate => candidate.MustBalance, candidate => !HoldingFold.IsBalanced(candidate.Items));
            this.Then()
                .Yield(_ => new EventProblem(activity.EventId, $"The {activity.Envelope.Type} doesn't balance: its items' amounts must sum to zero (they sum to {activity.Items.Sum(item => item.Amount ?? 0m)})."));
        }
    }
}
