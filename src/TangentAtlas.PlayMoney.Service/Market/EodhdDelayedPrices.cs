// <copyright file="EodhdDelayedPrices.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Service.Market
{
    using System;
    using System.Collections.Generic;

    /// <summary>Every US security's delayed price at one moment.</summary>
    /// <param name="Prices">The prices, by code without the exchange suffix.</param>
    /// <param name="AsOf">
    /// The moment: the latest time any of them carries, since a security that last traded earlier still stands at that price.
    /// Null when EODHD answered with none.
    /// </param>
    public sealed record EodhdDelayedPrices(IReadOnlyList<KeyValuePair<string, decimal>> Prices, DateTimeOffset? AsOf);
}
