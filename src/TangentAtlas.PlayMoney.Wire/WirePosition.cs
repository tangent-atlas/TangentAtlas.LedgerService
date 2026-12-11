// <copyright file="WirePosition.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    /// <summary>A position.</summary>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Quantity">The shares.</param>
    public sealed record WirePosition(string SecurityId, decimal Quantity);
}
