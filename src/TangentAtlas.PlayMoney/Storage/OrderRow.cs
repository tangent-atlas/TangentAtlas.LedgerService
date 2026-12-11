// <copyright file="OrderRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System;

    /// <summary>A row of the Order table.</summary>
    /// <param name="OrderId">The order.</param>
    /// <param name="AccountNumber">Its account.</param>
    /// <param name="ClientOrderId">The client's ID for it.</param>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Side">Its side, as a number.</param>
    /// <param name="Quantity">Shares.</param>
    /// <param name="Type">Its type, as a number.</param>
    /// <param name="Duration">Its duration, as a number.</param>
    /// <param name="Status">Its status, as a number.</param>
    /// <param name="EnteredAt">When taken.</param>
    /// <param name="Reason">Why rejected, if it was.</param>
    /// <param name="FillPartly">Whether it was told to fill only in part.</param>
    public sealed record OrderRow(string OrderId, string AccountNumber, string ClientOrderId, string SecurityId, int Side, decimal Quantity, int Type, int Duration, int Status, DateTimeOffset EnteredAt, string? Reason, bool FillPartly);
}
