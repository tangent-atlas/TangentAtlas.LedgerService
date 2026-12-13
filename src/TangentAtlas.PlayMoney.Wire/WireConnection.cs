// <copyright file="WireConnection.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>A customer's connection: sent back as "Authorization: Bearer {customerId}:{token}".</summary>
    /// <param name="CustomerId">The customer.</param>
    /// <param name="Token">The token.</param>
    public sealed record WireConnection(string CustomerId, string Token);
}
