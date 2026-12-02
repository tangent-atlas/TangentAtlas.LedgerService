// <copyright file="NodeStatus.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// The lifecycle status of a node.  Stored as a number: never renumber.
    /// </summary>
    public enum NodeStatus
    {
        /// <summary>The node is active.</summary>
        Active = 0,

        /// <summary>Closed: hidden, its history kept and still counted in its portfolios' records.  An account with history
        /// is closed, never deleted.</summary>
        Closed = 1,
    }
}
