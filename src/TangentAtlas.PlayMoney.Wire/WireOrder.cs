// <copyright file="WireOrder.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;
    using System.Collections.Generic;

    /// <summary>An order.</summary>
    /// <param name="OrderId">Its ID.</param>
    /// <param name="ClientOrderId">The client's ID, if kept.</param>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Side">Its side.</param>
    /// <param name="Quantity">Shares.</param>
    /// <param name="Type">Its type.</param>
    /// <param name="Duration">Its duration.</param>
    /// <param name="Status">"accepted", "working", "partlyFilled", "filled", "cancelRequested", "cancelled", "rejected", "expired".</param>
    /// <param name="EnteredAt">When taken.</param>
    /// <param name="Reason">Why rejected, if it was.</param>
    /// <param name="Executions">Its fills.</param>
    public sealed record WireOrder(string OrderId, string? ClientOrderId, string SecurityId, string Side, decimal Quantity, string Type, string Duration, string Status, DateTimeOffset EnteredAt, string? Reason, IReadOnlyList<WireExecution> Executions);
}
