// <copyright file="PostedOverrideRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using AtlasLedger.Model;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Posts an override's items while it is in force: from its effective time until it expires, by the rules' clock.
    /// </summary>
    [Name("Holdings.PostedOverride")]
    public sealed class PostedOverrideRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            ClockFact clock = default!;
            PositionOverrideEvent overriding = default!;
            this.When()
                .Match(() => clock)
                .Match(() => overriding, candidate => HoldingFold.IsInForce(candidate.Envelope.EffectiveTime, candidate.ExpiresTime, clock.Now))
                .Not<EventProblem>(problem => problem.EventId == overriding.EventId)
                .Not<CorrectionEvent>(correction => correction.Corrects == overriding.EventId);
            this.Then()
                .Yield(_ => new PostedLines(overriding.EventId, HoldingFold.Lines(overriding)));
        }
    }
}
