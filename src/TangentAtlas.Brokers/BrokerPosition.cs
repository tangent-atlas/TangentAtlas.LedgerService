// <copyright file="BrokerPosition.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>A holding of one security.</summary>
    /// <param name="SecurityId">The broker's security ID.</param>
    /// <param name="Quantity">The shares held.</param>
    public sealed record BrokerPosition(string SecurityId, decimal Quantity);
}
