// <copyright file="OpeningBalanceRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>
    /// What a Play Money account starts with, as its owner entered it.  The ledger writes the event.
    /// </summary>
    /// <param name="TransactionId">The request's key, from the caller: sent again, it changes nothing.</param>
    /// <param name="Amount">The balance, above zero; for a card or a loan, what is owed.</param>
    public sealed record OpeningBalanceRequest(Guid TransactionId, decimal Amount);
}
