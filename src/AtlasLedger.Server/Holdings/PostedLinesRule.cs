// <copyright file="PostedLinesRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Posts each account-activity event's items, unless the event is an override (posted while in force, below), has a
    /// problem, or has been corrected (its correction stands instead).
    /// </summary>
    [Name("Holdings.PostedLines")]
    public sealed class PostedLinesRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            AccountActivityEvent activity = default!;
            this.When()
                .Match(() => activity, candidate => candidate.Envelope.Type != EventType.PositionOverride)
                .Not<EventProblem>(problem => problem.EventId == activity.EventId)
                .Not<CorrectionEvent>(correction => correction.Corrects == activity.EventId);
            this.Then()
                .Yield(_ => new PostedLines(activity.EventId, HoldingFold.Lines(activity)));
        }
    }
}
