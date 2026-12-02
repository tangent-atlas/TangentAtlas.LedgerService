// <copyright file="OrderOrigin.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What created an order: filled in automatically, never typed.
    /// </summary>
    public enum OrderOrigin
    {
        /// <summary>A rebalance: the accounts brought back to their targets.</summary>
        Rebalance,

        /// <summary>A rule other than a rebalance (the rule's name is recorded with the order).</summary>
        Rule,

        /// <summary>An operator, by hand.</summary>
        Manual,
    }
}
