// <copyright file="ReadEventRule.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using AtlasLedger.Model.Primary;
    using NRules.Fluent.Dsl;

    /// <summary>
    /// Reads each event row into its kind's type: the facts every other rule works from.
    /// </summary>
    [Name("Events.Read")]
    public sealed class ReadEventRule : Rule
    {
        /// <inheritdoc/>
        public override void Define()
        {
            EventFact row = default!;
            this.When()
                .Match(() => row);
            this.Then()
                .Yield(_ => EventRows.Read(row));
        }
    }
}
