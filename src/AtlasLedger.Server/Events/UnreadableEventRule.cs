// <copyright file="UnreadableEventRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using AtlasLedger.Server.Holdings;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// An event that can't be read is a problem.
    /// </summary>
    [Name("Events.Unreadable")]
    public sealed class UnreadableEventRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            UnreadableEvent unreadable = default!;
            this.When()
                .Match(() => unreadable);
            this.Then()
                .Yield(_ => new EventProblem(unreadable.EventId, unreadable.Problem));
        }
    }
}
