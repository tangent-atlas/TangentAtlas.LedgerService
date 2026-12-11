// <copyright file="BrokerConnection.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>A customer's connection to a broker: what a request is made with.</summary>
    /// <param name="CustomerId">Who the connection is for, at the broker.</param>
    /// <param name="Credential">The broker's credential for it (a token), held by the caller and never logged.</param>
    public sealed record BrokerConnection(string CustomerId, string Credential)
    {
        /// <inheritdoc/>
        public override string ToString() => this.CustomerId;
    }
}
