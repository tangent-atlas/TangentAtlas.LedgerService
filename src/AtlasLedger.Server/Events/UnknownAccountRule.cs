// <copyright file="UnknownAccountRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An account-activity event for an account the tenant doesn't have is a problem.
    /// </summary>
    [Name("Events.UnknownAccount")]
    public sealed class UnknownAccountRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountActivityEvent activity = default!;
            this.When()
                .Match(() => activity)
                .Not<AccountFact>(account => account.AccountId == activity.AccountId);
            this.Then()
                .Yield(_ => new EventProblem(activity.EventId, $"Account {activity.AccountId} doesn't exist."));
        }
    }
}
