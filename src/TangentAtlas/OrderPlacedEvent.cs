// <copyright file="OrderPlacedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System.Collections.Generic;

    /// <summary>An order: an intention to trade, for one or more accounts, in one or more legs.</summary>
    public record OrderPlacedEvent : OrderEvent
    {
        /// <summary>Gets what created it.</summary>
        public required OrderOrigin Origin { get; init; }

        /// <summary>Gets the rule that created it, for a rule's order.</summary>
        public string? RuleName { get; init; }

        /// <summary>Gets its legs.</summary>
        public required IReadOnlyList<OrderLeg> Legs { get; init; }

        /// <summary>Gets how it is linked to other orders, if it is.</summary>
        public OrderLink? Link { get; init; }
    }
}
