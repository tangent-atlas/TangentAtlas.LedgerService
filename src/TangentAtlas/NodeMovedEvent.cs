// <copyright file="NodeMovedEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// A portfolio or an account moved to another parent in the household's tree, at the close of <see cref="Date"/>: from
    /// then on its value and flows count in its new parents, not its old.  Recorded in the same transaction as the change to
    /// its <c>Edge</c>, whose <c>Since</c> is the same day.  A move is a transfer at that close, out of the old portfolios and
    /// into the new; nothing before it is rewritten.
    /// </summary>
    public sealed record NodeMovedEvent : LedgerEvent
    {
        /// <summary>Gets the portfolio or account that moved.</summary>
        public required Guid NodeId { get; init; }

        /// <summary>Gets its parent before the move; null when it had none (it was just added).</summary>
        public Guid? FromParentNodeId { get; init; }

        /// <summary>Gets its parent after the move.</summary>
        public required Guid ToParentNodeId { get; init; }

        /// <summary>Gets the market day at whose close it moved.</summary>
        public required DateOnly Date { get; init; }

        /// <summary>Gets why, in the customer's words, if he gave a reason.</summary>
        public string? Reason { get; init; }
    }
}
