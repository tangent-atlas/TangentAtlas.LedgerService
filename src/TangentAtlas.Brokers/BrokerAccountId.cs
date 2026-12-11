// <copyright file="BrokerAccountId.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>
    /// An account at a broker, by the number the customer knows.  A broker that addresses accounts by a key of its own (a hash)
    /// has its adapter look the key up and remember it.
    /// </summary>
    /// <param name="Number">The account number.</param>
    public sealed record BrokerAccountId(string Number)
    {
        /// <inheritdoc/>
        public override string ToString() => this.Number;
    }
}
