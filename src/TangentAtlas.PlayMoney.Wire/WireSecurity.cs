// <copyright file="WireSecurity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>A security.</summary>
    /// <param name="Id">Its ID.</param>
    /// <param name="Symbol">Its symbol.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Kind">"stock", "exchangeTradedFund", "mutualFund" or another.</param>
    /// <param name="Exchange">Its exchange.</param>
    /// <param name="Currency">Its currency.</param>
    public sealed record WireSecurity(string Id, string Symbol, string Name, string Kind, string Exchange, string Currency);
}
