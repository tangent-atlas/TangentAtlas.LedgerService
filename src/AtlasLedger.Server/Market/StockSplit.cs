// <copyright file="StockSplit.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market
{
    using System;

    /// <summary>
    /// A split.
    /// </summary>
    /// <param name="Date">The day it takes effect, at the open.</param>
    /// <param name="Ratio">The shares each share becomes.</param>
    public sealed record StockSplit(DateOnly Date, decimal Ratio);
}
