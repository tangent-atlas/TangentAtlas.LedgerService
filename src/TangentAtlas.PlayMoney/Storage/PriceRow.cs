// <copyright file="PriceRow.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace TangentAtlas.PlayMoney.Storage
{
    using System;

    /// <summary>A row of the Price table: a security's latest price and close.</summary>
    /// <param name="SecurityId">The security.</param>
    /// <param name="Last">The last price.</param>
    /// <param name="Close">The last close.</param>
    /// <param name="Time">When the last price was set.</param>
    public sealed record PriceRow(string SecurityId, decimal Last, decimal? Close, DateTimeOffset Time);
}
