// <copyright file="TransactionStatus.cs" company="Tangent Atlas">
// Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    /// <summary>
    /// What became of a transaction sent to the ledger.
    /// </summary>
    public enum TransactionStatus
    {
        /// <summary>Committed, and durable.</summary>
        Committed,

        /// <summary>Already committed: sent before, nothing changed.</summary>
        AlreadyCommitted,

        /// <summary>Refused: nothing was written.  The problems say why.</summary>
        Refused,
    }
}
