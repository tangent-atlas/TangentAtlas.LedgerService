// <copyright file="WireTransaction.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;

    /// <summary>A transaction.</summary>
    /// <param name="TransactionId">Its ID.</param>
    /// <param name="Kind">"trade", "dividend", "interest", "deposit", "withdrawal", "sharesIn", "sharesOut", "split", "fee" or another.</param>
    /// <param name="TradeDate">The day, yyyy-MM-dd.</param>
    /// <param name="SettlementDate">The settlement day, if any.</param>
    /// <param name="SecurityId">The security, if any.</param>
    /// <param name="Quantity">The change in shares.</param>
    /// <param name="Amount">The change in cash.</param>
    /// <param name="Fees">The fees.</param>
    /// <param name="OrderId">The order, if any.</param>
    /// <param name="Description">The words for it.</param>
    /// <param name="Time">When.</param>
    public sealed record WireTransaction(string TransactionId, string Kind, string TradeDate, string? SettlementDate, string? SecurityId, decimal Quantity, decimal Amount, decimal Fees, string? OrderId, string Description, DateTimeOffset Time);
}
