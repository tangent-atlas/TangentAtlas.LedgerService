// <copyright file="BrokerPrice.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>
    /// Prices as an exchange sets them.  A closing auction sets a whole-cent price (a hundredth of a cent under a dollar), but
    /// EODHD publishes about a fifth of its closes with a fraction of a cent (December 22: MU at 773.915).  Every price read from
    /// it is put on the exchange's step first, so a trade fills, and an account is valued, at a price a real broker would show
    /// (founder, December 26).
    /// </summary>
    public static class BrokerPrice
    {
        /// <summary>Rounds a price to the exchange's step: a cent from a dollar up, a hundredth of a cent below; a half goes up.</summary>
        /// <param name="price">The price as published.</param>
        /// <returns>The price as traded.</returns>
        public static decimal AsTraded(decimal price) => Math.Round(price, price >= 1m ? 2 : 4, MidpointRounding.AwayFromZero);
    }
}
