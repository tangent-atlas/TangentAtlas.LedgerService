// <copyright file="CustomerRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    /// <summary>A row of the Customer table.  Only a hash of the customer's token is kept.</summary>
    /// <param name="CustomerId">The customer.</param>
    /// <param name="CustomerKey">The opener's key for the customer.</param>
    /// <param name="TokenHash">The SHA-256 of the current token, in hex.</param>
    public sealed record CustomerRow(string CustomerId, string CustomerKey, string TokenHash);
}
