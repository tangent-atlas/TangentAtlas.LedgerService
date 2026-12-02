// <copyright file="AccountFlow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Holdings
{
    using System;
    using AtlasLedger.Model;

    /// <summary>
    /// What has been paid into an account less what has been taken out: its deposits less its withdrawals, in the account's
    /// currency.  Derived; never persisted.  (Opening balances are not counted: they bring holdings, not money paid in.)
    /// </summary>
    /// <param name="AccountId">The account.</param>
    /// <param name="NetContributions">Deposits less withdrawals.</param>
    public sealed record AccountFlow(Guid AccountId, decimal NetContributions, string Currency = CurrencyCode.UnitedStatesDollar);
}
