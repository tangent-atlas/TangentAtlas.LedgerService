// <copyright file="HoldingsChangeRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// What a Play Money account should hold, as its owner entered it.  The ledger works out what changes and writes the
    /// events.
    /// </summary>
    /// <param name="TransactionId">The request's key, from the caller: sent again, it changes nothing.</param>
    /// <param name="Holdings">The holdings to set; one left out stays as it is.</param>
    /// <param name="Cash">The cash to set; none leaves it as it is.</param>
    public sealed record HoldingsChangeRequest(Guid TransactionId, IReadOnlyList<HoldingQuantity> Holdings, decimal? Cash = null);
}
