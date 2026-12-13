// <copyright file="PositionRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    /// <summary>A row of the Position table; a quantity of zero is a position closed.</summary>
    /// <param name="AccountNumber">The account.</param>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Quantity">The shares.</param>
    public sealed record PositionRow(string AccountNumber, string SecurityId, decimal Quantity);
}
