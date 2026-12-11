// <copyright file="WireCustomerRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>POST /v1/play/customers.</summary>
    /// <param name="CustomerKey">The caller's key for the customer.</param>
    public sealed record WireCustomerRequest(string CustomerKey);
}
