// <copyright file="OrderReplacedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>An order replacing another: the other is no longer worked (what it filled stands), and this one is.</summary>
    public sealed record OrderReplacedEvent : OrderPlacedEvent
    {
        /// <summary>Gets the order it replaces.</summary>
        public required Guid Replaces { get; init; }
    }
}
