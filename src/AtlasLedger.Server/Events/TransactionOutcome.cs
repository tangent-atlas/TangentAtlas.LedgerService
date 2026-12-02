// <copyright file="TransactionOutcome.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Events
{
    using AtlasLedger.Model;

    /// <summary>
    /// What became of a transaction written to a tenant's log, before it is durable.
    /// </summary>
    /// <param name="Result">The answer to send, once its sequence is durable.</param>
    /// <param name="IsConflict">Whether it was refused because its key, or one of its events, was already used for something else.</param>
    public sealed record TransactionOutcome(TransactionResult Result, bool IsConflict = false)
    {
        /// <summary>Gets the sequence to wait on before answering: the commit, or for a transaction already committed, its last event.</summary>
        public long? Sequence => this.Result.Sequence;
    }
}
