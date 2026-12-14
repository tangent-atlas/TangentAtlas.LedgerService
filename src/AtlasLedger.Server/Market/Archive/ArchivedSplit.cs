// <copyright file="ArchivedSplit.cs" company="Tangent Atlas">
//    Copyright © Tangent Atlas. All rights reserved.
// </copyright>
// <author>Donald Airey</author>
namespace AtlasLedger.Server.Market.Archive
{
    using System;

    /// <summary>A split as EODHD gave it (eodhd.Split).</summary>
    /// <param name="Code">EODHD's code.</param>
    /// <param name="Exchange">EODHD's exchange.</param>
    /// <param name="Date">The day it took effect.</param>
    /// <param name="Ratio">The ratio as EODHD writes it ("2.000000/1.000000").</param>
    public sealed record ArchivedSplit(string Code, string Exchange, DateOnly Date, string Ratio);
}
