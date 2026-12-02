// <copyright file="JournalEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;

    /// <summary>A movement between two of the tenant's accounts: the items leave <see cref="AccountActivityEvent.AccountId"/>
    /// and arrive at <see cref="ToAccountId"/>, so both sides are in one event.</summary>
    public sealed record JournalEvent : AccountActivityEvent
    {
        /// <summary>Gets the account the items arrive at.</summary>
        public required Guid ToAccountId { get; init; }
    }
}
