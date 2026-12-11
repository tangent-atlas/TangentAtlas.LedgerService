// <copyright file="BrokerQuote.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.Brokers
{
    using System;

    /// <summary>A security's latest price.</summary>
    /// <param name="SecurityId">The broker's security ID.</param>
    /// <param name="Last">The last price.</param>
    /// <param name="Close">The last close, if known.</param>
    /// <param name="Bid">The bid, if known.</param>
    /// <param name="Ask">The ask, if known.</param>
    /// <param name="Time">When the last price was set.</param>
    /// <param name="Kind">How current it is.</param>
    public sealed record BrokerQuote(string SecurityId, decimal Last, decimal? Close, decimal? Bid, decimal? Ask, DateTimeOffset Time, BrokerQuoteKind Kind);
}
