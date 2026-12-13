// <copyright file="BrokerExecution.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>A fill, in whole or part, of an order.</summary>
    /// <param name="ExecutionId">The broker's ID for the fill.</param>
    /// <param name="Quantity">The shares filled.</param>
    /// <param name="Price">The price.</param>
    /// <param name="Time">When.</param>
    public sealed record BrokerExecution(string ExecutionId, decimal Quantity, decimal Price, DateTimeOffset Time);
}
