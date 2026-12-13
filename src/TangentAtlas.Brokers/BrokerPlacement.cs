// <copyright file="BrokerPlacement.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>What became of one order sent to be placed.</summary>
    /// <param name="ClientOrderId">Our ID for the order.</param>
    /// <param name="OrderId">The broker's order ID, if it took the order.</param>
    /// <param name="Failure">Why it didn't, if it didn't.</param>
    public sealed record BrokerPlacement(string ClientOrderId, string? OrderId, BrokerFailure? Failure)
    {
        /// <summary>Gets a value indicating whether the broker took the order.</summary>
        public bool IsPlaced => this.OrderId is not null;
    }
}
