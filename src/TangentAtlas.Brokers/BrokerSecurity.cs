// <copyright file="BrokerSecurity.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>A security as a broker lists it.  It belongs to that broker: another broker's MSFT is another security.</summary>
    /// <param name="Id">The broker's ID for it, which never changes.</param>
    /// <param name="Symbol">Its symbol, in the broker's form (BRK.B or BRK/B).</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Kind">What kind of security it is.</param>
    /// <param name="Exchange">Where it is listed.</param>
    /// <param name="Currency">The currency it is priced in.</param>
    public sealed record BrokerSecurity(string Id, string Symbol, string Name, BrokerSecurityKind Kind, string Exchange, string Currency);
}
