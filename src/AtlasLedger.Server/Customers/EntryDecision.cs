// <copyright file="EntryDecision.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Customers
{
    using System.Collections.Generic;
    using AtlasLedger.Server.Events;
    using TangentAtlas.Brokers;

    /// <summary>
    /// What becomes of an entry: done here (written, already as asked, or refused), or transfers for the account's broker to make.
    /// </summary>
    /// <param name="Outcome">What became of it; null when it goes to the broker.</param>
    /// <param name="AccountNumber">The account's number at the broker.</param>
    /// <param name="AccountName">The account's name, for opening it there.</param>
    /// <param name="Moves">The transfers.</param>
    public sealed record EntryDecision(TransactionOutcome? Outcome, string? AccountNumber, string? AccountName, IReadOnlyList<BrokerTransfer> Moves);
}
