// <copyright file="WireExecution.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;

    /// <summary>A fill.</summary>
    /// <param name="ExecutionId">Its ID.</param>
    /// <param name="Quantity">Shares.</param>
    /// <param name="Price">Price.</param>
    /// <param name="Time">When.</param>
    public sealed record WireExecution(string ExecutionId, decimal Quantity, decimal Price, DateTimeOffset Time);
}
