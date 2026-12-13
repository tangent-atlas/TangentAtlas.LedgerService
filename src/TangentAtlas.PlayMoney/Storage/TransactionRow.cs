// <copyright file="TransactionRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System;

    /// <summary>A row of the Transaction table.</summary>
    /// <param name="TransactionId">The transaction.</param>
    /// <param name="AccountNumber">Its account.</param>
    /// <param name="Kind">Its kind, as a number.</param>
    /// <param name="TradeDate">The day.</param>
    /// <param name="SettlementDate">The settlement day.</param>
    /// <param name="SecurityId">The security, if any.</param>
    /// <param name="Quantity">The change in shares.</param>
    /// <param name="Amount">The change in cash.</param>
    /// <param name="Fees">The fees.</param>
    /// <param name="OrderId">The order, if any.</param>
    /// <param name="Description">The words for it.</param>
    /// <param name="Time">When.</param>
    /// <param name="RequestKey">The caller's key, for a movement of cash or shares.</param>
    public sealed record TransactionRow(string TransactionId, string AccountNumber, int Kind, DateOnly TradeDate, DateOnly? SettlementDate, string? SecurityId, decimal Quantity, decimal Amount, decimal Fees, string? OrderId, string Description, DateTimeOffset Time, string? RequestKey);
}
