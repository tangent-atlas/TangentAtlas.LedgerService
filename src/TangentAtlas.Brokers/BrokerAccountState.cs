// <copyright file="BrokerAccountState.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;
    using System.Collections.Generic;

    /// <summary>An account's cash and positions at a moment.</summary>
    /// <param name="Account">The account.</param>
    /// <param name="AsOf">When, by the broker's clock.</param>
    /// <param name="Cash">Its cash, in its settlement currency.</param>
    /// <param name="Positions">Its positions, one per security, none of zero.</param>
    public sealed record BrokerAccountState(BrokerAccountId Account, DateTimeOffset AsOf, decimal Cash, IReadOnlyList<BrokerPosition> Positions);
}
