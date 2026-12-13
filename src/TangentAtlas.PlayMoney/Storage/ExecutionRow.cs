// <copyright file="ExecutionRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System;

    /// <summary>A row of the Execution table.</summary>
    /// <param name="ExecutionId">The fill.</param>
    /// <param name="OrderId">Its order.</param>
    /// <param name="Quantity">Shares.</param>
    /// <param name="Price">Price.</param>
    /// <param name="Time">When.</param>
    public sealed record ExecutionRow(string ExecutionId, string OrderId, decimal Quantity, decimal Price, DateTimeOffset Time);
}
