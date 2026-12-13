// <copyright file="WireSharesRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>POST /v1/play/accounts/{number}/shares.</summary>
    /// <param name="RequestKey">The caller's key for the movement.</param>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Quantity">Positive in, negative out.</param>
    public sealed record WireSharesRequest(string RequestKey, string SecurityId, decimal Quantity);
}
