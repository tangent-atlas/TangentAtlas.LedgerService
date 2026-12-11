// <copyright file="BrokerTransaction.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>
    /// Something that changed an account.  A trade holds both sides: the change in shares and the change in cash.  A broker may
    /// change a transaction after first reporting it (a correction); its ID stays the same.
    /// </summary>
    /// <param name="TransactionId">The broker's ID for it.</param>
    /// <param name="Kind">What it did.</param>
    /// <param name="TradeDate">The day it happened.</param>
    /// <param name="SettlementDate">The day it settles, if the broker says.</param>
    /// <param name="SecurityId">The security, if any.</param>
    /// <param name="Quantity">The change in shares: positive in, negative out.</param>
    /// <param name="Amount">The change in cash, net of fees: positive in, negative out.</param>
    /// <param name="Fees">The fees in it.</param>
    /// <param name="OrderId">The broker's order ID, for a trade from an order.</param>
    /// <param name="Description">The broker's own words for it.</param>
    /// <param name="Time">When, by the broker's clock.</param>
    public sealed record BrokerTransaction(
        string TransactionId,
        BrokerTransactionKind Kind,
        DateOnly TradeDate,
        DateOnly? SettlementDate,
        string? SecurityId,
        decimal Quantity,
        decimal Amount,
        decimal Fees,
        string? OrderId,
        string Description,
        DateTimeOffset Time);
}
