// <copyright file="WirePlacement.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>What became of one order placed.</summary>
    /// <param name="ClientOrderId">The client's ID.</param>
    /// <param name="OrderId">The order's ID, if taken.</param>
    /// <param name="Error">Why not, if not.</param>
    public sealed record WirePlacement(string ClientOrderId, string? OrderId, WireError? Error);
}
