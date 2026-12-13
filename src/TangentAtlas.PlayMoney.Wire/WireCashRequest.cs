// <copyright file="WireCashRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>POST /v1/play/accounts/{number}/cash.</summary>
    /// <param name="RequestKey">The caller's key for the movement.</param>
    /// <param name="Amount">Positive in, negative out.</param>
    public sealed record WireCashRequest(string RequestKey, decimal Amount);
}
