// <copyright file="BrokerSecurityKind.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    /// <summary>What kind of security it is.</summary>
    public enum BrokerSecurityKind
    {
        /// <summary>A kind this list doesn't name.</summary>
        Other = 0,

        /// <summary>A company's shares.</summary>
        Stock = 1,

        /// <summary>An exchange-traded fund.</summary>
        ExchangeTradedFund = 2,

        /// <summary>A mutual fund.</summary>
        MutualFund = 3,
    }
}
