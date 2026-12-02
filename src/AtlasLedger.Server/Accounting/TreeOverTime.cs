// <copyright file="TreeOverTime.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Accounting
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using AtlasLedger.Model;
    using AtlasLedger.Model.Primary;

    /// <summary>
    /// Where a node was in the household's tree on a given day, from its edge and its moves: the history follows the account,
    /// and a portfolio counts an account only for the days it was beneath it.
    /// </summary>
    /// <remarks>
    /// A move at the close of a day leaves the node in its old parent that day and puts it in its new parent from the next.
    /// A node with no moves has been in its current parent all along.  A move with no "from" (the node was just added) means
    /// it was in no parent before.
    /// </remarks>
    public sealed class TreeOverTime
    {
        private readonly Dictionary<Guid, Guid> current;

        private readonly Dictionary<Guid, NodeMovedEvent[]> moves;

        /// <summary>
        /// Initializes a new instance of the <see cref="TreeOverTime"/> class.
        /// </summary>
        /// <param name="edges">The tenant's edges: where each node is now.</param>
        /// <param name="moves">Every move recorded.</param>
        public TreeOverTime(IEnumerable<EdgeFact> edges, IEnumerable<NodeMovedEvent> moves)
        {
            ArgumentNullException.ThrowIfNull(edges);
            ArgumentNullException.ThrowIfNull(moves);
            this.current = edges.ToDictionary(edge => edge.ChildNodeId, edge => edge.ParentNodeId);
            this.moves = moves
                .GroupBy(move => move.NodeId)
                .ToDictionary(group => group.Key, group => group.OrderBy(move => move.Date).ToArray());
        }

        /// <summary>
        /// A node's parent on a day.
        /// </summary>
        /// <param name="nodeId">The node.</param>
        /// <param name="day">The day.</param>
        /// <returns>Its parent that day; null when it had none.</returns>
        public Guid? ParentOn(Guid nodeId, DateOnly day)
        {
            if (!this.moves.TryGetValue(nodeId, out var list))
            {
                return this.current.TryGetValue(nodeId, out var parent) ? parent : null;
            }

            Guid? result = list[0].FromParentNodeId;
            foreach (var move in list)
            {
                if (move.Date < day)
                {
                    result = move.ToParentNodeId;
                }
            }

            return result;
        }

        /// <summary>
        /// Whether a node was beneath a portfolio on a day (anywhere below it, through its parents that day).
        /// </summary>
        /// <param name="nodeId">The node.</param>
        /// <param name="portfolioId">The portfolio.</param>
        /// <param name="day">The day.</param>
        /// <returns>True when it was.</returns>
        public bool IsBeneath(Guid nodeId, Guid portfolioId, DateOnly day)
        {
            var seen = new HashSet<Guid> { nodeId };
            for (var parent = this.ParentOn(nodeId, day); parent is { } id && seen.Add(id); parent = this.ParentOn(id, day))
            {
                if (id == portfolioId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether a node has ever been beneath a portfolio: now, or on a day before any of the moves of it or of its parents.
        /// </summary>
        /// <param name="nodeId">The node.</param>
        /// <param name="portfolioId">The portfolio.</param>
        /// <returns>True when it has.</returns>
        public bool IsBeneathEver(Guid nodeId, Guid portfolioId) =>
            this.moves.Values.SelectMany(list => list).Select(move => move.Date).Append(DateOnly.MaxValue).Append(DateOnly.MinValue)
                .Distinct()
                .Any(day => this.IsBeneath(nodeId, portfolioId, day));
    }
}
