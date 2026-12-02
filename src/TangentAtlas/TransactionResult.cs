// <copyright file="TransactionResult.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The ledger's answer to a transaction.
    /// </summary>
    /// <param name="TransactionId">The transaction, if it could be read.</param>
    /// <param name="Status">What became of it.</param>
    /// <param name="Sequence">Its place in the log, if committed.</param>
    /// <param name="Problems">Every reason it was refused.</param>
    /// <param name="Line">Its line, in a stream.</param>
    public sealed record TransactionResult(Guid? TransactionId, TransactionStatus Status, long? Sequence, IReadOnlyList<string> Problems, int? Line = null);
}
