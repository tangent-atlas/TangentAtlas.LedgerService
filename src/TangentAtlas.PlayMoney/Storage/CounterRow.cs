// <copyright file="CounterRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    /// <summary>A row of the Counter table: the Brokerage's ID sequence.</summary>
    /// <param name="Name">The counter.</param>
    /// <param name="Value">Its value.</param>
    public sealed record CounterRow(string Name, long Value);
}
