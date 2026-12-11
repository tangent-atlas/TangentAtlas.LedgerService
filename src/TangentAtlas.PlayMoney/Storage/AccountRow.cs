// <copyright file="AccountRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    /// <summary>A row of the Account table.</summary>
    /// <param name="AccountNumber">The account.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="CustomerId">Its customer.</param>
    /// <param name="Cash">Its cash.</param>
    public sealed record AccountRow(string AccountNumber, string Name, string CustomerId, decimal Cash, bool IsMargin = false, decimal MarginLimit = 0m);
}
