// <copyright file="WireCancellation.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>DELETE /v1/accounts/{number}/orders/{orderId}.</summary>
    /// <param name="OrderId">The order.</param>
    /// <param name="Status">Its status now.</param>
    /// <param name="Reason">Why it couldn't be cancelled, if it couldn't.</param>
    public sealed record WireCancellation(string OrderId, string Status, string? Reason);
}
