// <copyright file="WireAccountRequest.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>POST /v1/play/accounts.</summary>
    /// <param name="Number">The account number.</param>
    /// <param name="Name">Its name.</param>
    public sealed record WireAccountRequest(string Number, string Name);
}
