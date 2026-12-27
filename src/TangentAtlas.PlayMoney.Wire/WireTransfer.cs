// <copyright file="WireTransfer.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>One movement in POST /v1/play/accounts/{number}/transfers, whose body is a list of them: all are made, or none.</summary>
    /// <param name="RequestKey">The caller's key for the movement.</param>
    /// <param name="SecurityId">The security; null for cash.</param>
    /// <param name="Quantity">Shares, or cash: positive in, negative out.</param>
    public sealed record WireTransfer(string RequestKey, string? SecurityId, decimal Quantity);
}
