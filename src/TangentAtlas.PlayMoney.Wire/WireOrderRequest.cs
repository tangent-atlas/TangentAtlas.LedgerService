// <copyright file="WireOrderRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>An order to preview.</summary>
    /// <param name="ClientOrderId">The client's ID.</param>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Side">"buy", "sell", "sellShort", "buyToCover".</param>
    /// <param name="Quantity">Shares.</param>
    /// <param name="Type">"market", "marketOnClose", "limit", "stop", "stopLimit".</param>
    /// <param name="Duration">"day", "goodUntilCancelled".</param>
    /// <param name="LimitPrice">The limit.</param>
    /// <param name="StopPrice">The stop.</param>
    public sealed record WireOrderRequest(string ClientOrderId, string SecurityId, string Side, decimal Quantity, string Type, string Duration, decimal? LimitPrice, decimal? StopPrice);
}
