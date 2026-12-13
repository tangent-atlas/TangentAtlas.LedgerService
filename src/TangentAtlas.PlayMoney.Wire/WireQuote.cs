// <copyright file="WireQuote.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Wire
{
    using System;

    /// <summary>A quote.</summary>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Last">The last price.</param>
    /// <param name="Close">The last close.</param>
    /// <param name="Bid">The bid.</param>
    /// <param name="Ask">The ask.</param>
    /// <param name="Time">When.</param>
    /// <param name="Kind">"realTime", "delayed", "close" or "simulated".</param>
    public sealed record WireQuote(string SecurityId, decimal Last, decimal? Close, decimal? Bid, decimal? Ask, DateTimeOffset Time, string Kind);
}
