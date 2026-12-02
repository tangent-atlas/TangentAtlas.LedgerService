// <copyright file="AccountActivityEvent.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Model
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// An event that changes an account's holdings.  Its items are its effects: nothing else is stored.
    /// </summary>
    public abstract record AccountActivityEvent : LedgerEvent
    {
        /// <summary>Gets the account.</summary>
        public required Guid AccountId { get; init; }

        /// <summary>Gets the day it was traded or happened.</summary>
        public required DateOnly TradeDate { get; init; }

        /// <summary>Gets the day it settles, if it settles later.</summary>
        public DateOnly? SettlementDate { get; init; }

        /// <summary>Gets what moved.</summary>
        public required IReadOnlyList<ActivityItem> Items { get; init; }

        /// <summary>
        /// Gets a value indicating whether its items must balance: an exchange within the books.  A movement across the
        /// books' edge (a deposit, income, a fee) has its other side outside them.
        /// </summary>
        [JsonIgnore]
        public virtual bool MustBalance => false;
    }
}
